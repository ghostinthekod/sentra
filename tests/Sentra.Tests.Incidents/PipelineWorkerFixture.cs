using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Sentra.Contracts;
using Sentra.Incidents.Host;
using Sentra.Incidents.Infrastructure.Messaging;
using Sentra.Incidents.Infrastructure.Persistence;
using Sentra.Tests.Shared;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using Wolverine;
using Wolverine.Kafka;

namespace Sentra.Tests.Incidents;

/// <summary>
/// The Pipeline Worker running in-process against PostgreSQL and Kafka in containers, and a second small host
/// that stands in for the Ingestion API by publishing <see cref="AlertReceived"/> the same way.
/// </summary>
public sealed class PipelineWorkerFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("confluentinc/cp-kafka:7.9.0").Build();
    private IHost? _worker;
    private IHost? _alertSource;

    /// <summary>The instant the worker believes it is: the tests control the clock.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    /// <summary>How long an incident must be quiet before the worker triages it. Short, so tests do not wait long.</summary>
    public static TimeSpan SettleDelay { get; } = TimeSpan.FromSeconds(2);

    /// <summary>The grouping window the worker is configured with.</summary>
    public static TimeSpan Window { get; } = TimeSpan.FromMinutes(30);

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await Task.WhenAll(_postgres.StartAsync(ct), _kafka.StartAsync(ct));

        _alertSource = await Host.CreateDefaultBuilder()
            .UseWolverine(options =>
            {
                options.Discovery.DisableConventionalDiscovery();
                options.UseKafka(_kafka.GetBootstrapAddress()).AutoProvision();

                // As the Ingestion API creates it: enough partitions for worker replicas to share (ADR 0001).
                options.PublishMessage<AlertReceived>().ToKafkaTopic(Topics.Alerts)
                    .Specification(topic => topic.NumPartitions = 12);
            })
            .StartAsync(ct);

        _worker = BuildWorker(Window, SettleDelay);
        await _worker.MigrateIncidentsDatabaseAsync(ct);
        await _worker.StartAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(_worker, CancellationToken.None);
        await StopAsync(_alertSource, CancellationToken.None);
        await _postgres.DisposeAsync();
        await _kafka.DisposeAsync();
    }

    /// <summary>Starts one more Pipeline Worker on the same database and broker, as a second replica would run.</summary>
    public Task<IHost> StartReplicaAsync(TimeSpan settleDelay, CancellationToken ct) => StartReplicaAsync(settleDelay, null, ct);

    public async Task<IHost> StartReplicaAsync(TimeSpan settleDelay, Action<IServiceCollection>? replaceServices, CancellationToken ct)
    {
        var replica = BuildWorker(Window, settleDelay, replaceServices);
        await replica.StartAsync(ct);
        return replica;
    }

    /// <summary>Starts a Pipeline Worker whose triage is done by the agent, with this chat client as its model.</summary>
    public async Task<IHost> StartWorkerWithAgentAsync(IChatClient model, CancellationToken ct)
    {
        var worker = BuildWorker(Window, SettleDelay, services => services.AddSingleton(model), "--Incidents:Triage:Engine=Agent");
        await worker.StartAsync(ct);
        return worker;
    }

    /// <summary>Stops the worker the fixture started; <see cref="StartWorkerAsync"/> brings a new one up.</summary>
    public async Task StopWorkerAsync(CancellationToken ct)
    {
        await StopAsync(_worker, ct);
        _worker = null;
    }

    /// <summary>A client for the worker's operator endpoints, with this access token, or none.</summary>
    internal HttpClient OperatorClient(string? accessToken) => WorkerHttp.ClientFor(_worker!, accessToken);

    /// <summary>A client for the worker's HTTP port that sends no token, as the cluster's probes do.</summary>
    internal HttpClient ClusterClient() => WorkerHttp.ClientFor(_worker!, accessToken: null);

    /// <summary>How many messages the worker gave up on and set aside.</summary>
    public async Task<long> CountDeadLettersAsync(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select count(*) from wolverine_incidents.wolverine_dead_letters", connection);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    /// <summary>The transaction that last wrote this dead letter's row (Postgres' <c>xmin</c>), or "none" while it has no row.</summary>
    public async Task<string> DeadLetterWrittenByAsync(Guid id, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select xmin::text from wolverine_incidents.wolverine_dead_letters where id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync(ct) as string ?? "none";
    }

    /// <summary>Waits until the dead letter is set aside again by a write other than this one.</summary>
    public async Task DeadLetterRewrittenAsync(Guid id, string earlierWrite, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(90);
        while (await DeadLetterWrittenByAsync(id, ct) is var write && (write == "none" || write == earlierWrite))
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Dead letter {id} was not set aside again after 90 seconds.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
    }

    /// <summary>The alert's status in the worker's durable inbox, read on a connection of its own, or "none".</summary>
    public Task<string> InboxStatusOfAsync(Guid alertId, CancellationToken ct) => InboxRowOfAsync("status", alertId, ct);

    /// <summary>The transaction that last wrote the alert's row in the worker's durable inbox (Postgres' <c>xmin</c>), or "none".</summary>
    public Task<string> InboxTransactionOfAsync(Guid alertId, CancellationToken ct) => InboxRowOfAsync("xmin::text", alertId, ct);

    /// <summary>The transaction that stored the alert in its incident (Postgres' <c>xmin</c>), or "none".</summary>
    public async Task<string> TransactionThatStoredAlertAsync(Guid alertId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select xmin::text from incidents.incident_alerts where alert_id = @alertId", connection);
        command.Parameters.AddWithValue("alertId", alertId);
        return await command.ExecuteScalarAsync(ct) as string ?? "none";
    }

    private async Task<string> InboxRowOfAsync(string column, Guid alertId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        // The body is stored as binary, so the alert id's UTF-8 bytes are searched for in it.
        await using var command = new NpgsqlCommand(
            $"""
            select {column} from wolverine_incidents.wolverine_incoming_envelopes
            where message_type = 'sentra.alert-received' and position(convert_to(@alertId, 'UTF8') in body) > 0
            """,
            connection);
        command.Parameters.AddWithValue("alertId", alertId.ToString());
        return await command.ExecuteScalarAsync(ct) as string ?? "none";
    }

    public async Task StartWorkerAsync(CancellationToken ct) => _worker = await StartReplicaAsync(SettleDelay, ct);

    /// <summary>Waits until this many workers are in the consumer group and each has partitions of the alerts topic.</summary>
    public async Task WaitForWorkersSharingTheAlertsTopicAsync(int workers, CancellationToken ct)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = _kafka.GetBootstrapAddress() }).Build();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(90);
        while (DateTime.UtcNow < deadline)
        {
            var groups = await admin.DescribeConsumerGroupsAsync([IncidentsMessaging.ConsumerGroup]);
            var members = groups.ConsumerGroupDescriptions[0].Members;
            if (members.Count == workers && members.All(member => member.Assignment.TopicPartitions.Count > 0))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
        }

        throw new TimeoutException($"The consumer group did not settle on {workers} worker(s) with partitions.");
    }

    /// <summary>The database the fixture's worker uses, migrated before the worker started.</summary>
    public string DatabaseConnectionString => _postgres.GetConnectionString();

    /// <summary>A new, empty database in the same PostgreSQL container, as a first deployment meets it.</summary>
    public async Task<string> EmptyDatabaseAsync(CancellationToken ct)
    {
        var name = $"empty_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync(ct);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
            await create.ExecuteNonQueryAsync(ct);
        }

        return new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = name }.ConnectionString;
    }

    /// <summary>A worker host that is built and not started, wired to the same containers.</summary>
    public IHost BuildWorker(
        TimeSpan window, TimeSpan settleDelay, Action<IServiceCollection>? replaceServices = null, params string[] settings) =>
        PipelineWorker.Build(
        [
            $"--ConnectionStrings:sentra={_postgres.GetConnectionString()}",
            $"--ConnectionStrings:kafka={_kafka.GetBootstrapAddress()}",
            $"--Incidents:Grouping:Window={window:c}",
            $"--Incidents:Triage:SettleDelay={settleDelay:c}",

            // The rules, unless a test says otherwise: their verdicts are the same on every run.
            "--Incidents:Triage:Engine=Rules",

            // The model on this machine, which asks for no key. No test reaches it: tests replace the chat client.
            "--Incidents:Triage:Model:Provider=Ollama",

            // A key in this machine's environment must not reach a test.
            "--Incidents:Triage:Claude:ApiKey=",

            // Each replica on a port of its own, signed in to as the tests' tokens say (ADR 0026).
            WorkerHttp.AnyFreePort,
            .. TestTokens.Settings.Select(setting => $"--{setting.Key}={setting.Value}"),
            .. settings,
        ],
        services =>
        {
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, TestTokens.Trust);
            services.AddSingleton<TimeProvider>(new FixedClock(Now));
            replaceServices?.Invoke(services);
        });

    public async Task PublishAsync(AlertReceived alert, CancellationToken ct)
    {
        // Wolverine's publish takes no token, so cancellation is honoured before the call.
        ct.ThrowIfCancellationRequested();
        var bus = _alertSource!.Services.GetRequiredService<IMessageBus>();
        var key = EntityPartitionKey.For(alert.TenantId, alert.EntityKind, alert.EntityId);
        await bus.PublishAsync(alert, new DeliveryOptions { PartitionKey = key });
    }

    /// <summary>Waits until the tenant's incidents hold the alert, then returns all incidents of the tenant, oldest first.</summary>
    public Task<IReadOnlyList<StoredIncident>> IncidentsOnceAlertIsHandledAsync(string tenantId, Guid alertId, CancellationToken ct) =>
        IncidentsOnceAsync(tenantId, incidents => incidents.Any(incident => incident.AlertIds.Contains(alertId)), ct);

    /// <summary>Waits until the tenant has this many incidents and each has a verdict, then returns them, oldest first.</summary>
    public Task<IReadOnlyList<StoredIncident>> IncidentsOnceTriagedAsync(string tenantId, int expectedIncidents, CancellationToken ct) =>
        IncidentsOnceAsync(
            tenantId, incidents => incidents.Count == expectedIncidents && incidents.All(incident => incident.Verdict is not null), ct);

    /// <summary>Waits until the tenant's incidents are as expected, then returns them, oldest first.</summary>
    public async Task<IReadOnlyList<StoredIncident>> IncidentsOnceAsync(
        string tenantId, Func<IReadOnlyList<StoredIncident>, bool> asExpected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var incidents = await IncidentsAsync(tenantId, ct);
            if (asExpected(incidents))
            {
                return incidents;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"The incidents of {tenantId} were not as expected after a minute.");
    }

    /// <summary>A scope of the worker's own services, for a test that plays the part of a handler.</summary>
    public AsyncServiceScope CreateWorkerScope() => _worker!.Services.CreateAsyncScope();

    public async Task<IReadOnlyList<StoredIncident>> IncidentsAsync(string tenantId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            """
            select i.id, i.entity_kind, i.entity_id, i.opened_at, i.window_ends_at, array_agg(a.alert_id), i.status, i.verdict_kind
            from incidents.incidents i join incidents.incident_alerts a on a.incident_id = i.id
            where i.tenant_id = @tenant
            group by i.id order by i.opened_at
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var incidents = new List<StoredIncident>();
        while (await reader.ReadAsync(ct))
        {
            incidents.Add(new StoredIncident(
                reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
                await reader.GetFieldValueAsync<DateTimeOffset>(3, ct), await reader.GetFieldValueAsync<DateTimeOffset>(4, ct),
                await reader.GetFieldValueAsync<Guid[]>(5, ct), reader.GetString(6), await reader.IsDBNullAsync(7, ct) ? null : reader.GetString(7)));
        }

        return incidents;
    }

    /// <summary>Stores one sign-in of a user, as the simulated sign-in history holds it.</summary>
    public async Task AddSignInAsync(string tenantId, string userId, DateTimeOffset at, string country, string city, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "insert into incidents.sign_ins (id, tenant_id, user_id, at, country, city) values (@id, @tenant, @user, @at, @country, @city)", connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("at", at);
        command.Parameters.AddWithValue("country", country);
        command.Parameters.AddWithValue("city", city);
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>The agent's trail stored with an incident, in the order the calls were made.</summary>
    public async Task<IReadOnlyList<(string Tool, string Input, string Result)>> TrailOfAsync(Guid incidentId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select trail::text from incidents.incidents where id = @incident", connection);
        command.Parameters.AddWithValue("incident", incidentId);
        using var stored = JsonDocument.Parse($"{await command.ExecuteScalarAsync(ct)}");
        return [.. stored.RootElement.EnumerateArray().Select(call => (Text(call, "tool"), Text(call, "input"), Text(call, "result")))];

        static string Text(JsonElement call, string property) => call.GetProperty(property).GetString()!;
    }

    public async Task<IReadOnlyList<string>> TablesOutsideSchemasAsync(string[] schemas, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            """
            select table_schema || '.' || table_name from information_schema.tables
            where table_schema not in ('pg_catalog', 'information_schema') and table_schema <> all(@schemas)
            """, connection);
        command.Parameters.AddWithValue("schemas", schemas);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var tables = new List<string>();
        while (await reader.ReadAsync(ct))
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    /// <summary>The messages of one type on a topic whose value contains the text, as a consumer in another module would read them.</summary>
    public List<T> MessagesAbout<T>(string topic, string messageType, string text, TimeSpan readFor) =>
        [.. RecordsContaining(topic, messageType, text, readFor)
            .Select(record => JsonSerializer.Deserialize<T>(record.Message.Value, JsonSerializerOptions.Web)!)];

    /// <summary>Reads a topic from the start with a plain Kafka client and returns the records of one message type whose value contains the text.</summary>
    public List<ConsumeResult<string, string>> RecordsContaining(string topic, string messageType, string text, TimeSpan readFor)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = _kafka.GetBootstrapAddress(),
            GroupId = $"test-reader-{Guid.NewGuid()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
        };
        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(topic);
        var found = new List<ConsumeResult<string, string>>();
        var deadline = DateTime.UtcNow + readFor;
        while (DateTime.UtcNow < deadline)
        {
            var record = consumer.Consume(TimeSpan.FromMilliseconds(500));
            if (record is not null && IsOfType(record, messageType) && record.Message.Value.Contains(text, StringComparison.Ordinal))
            {
                found.Add(record);
            }
        }

        return found;
    }

    private static bool IsOfType(ConsumeResult<string, string> record, string messageType) =>
        record.Message.Headers.TryGetLastBytes("message-type", out var bytes) && Encoding.UTF8.GetString(bytes) == messageType;

    private static async Task StopAsync(IHost? host, CancellationToken ct)
    {
        if (host is not null)
        {
            await host.StopAsync(ct);
            host.Dispose();
        }
    }
}

public sealed record StoredIncident(
    Guid Id, string EntityKind, string EntityId, DateTimeOffset OpenedAt, DateTimeOffset WindowEndsAt, Guid[] AlertIds,
    string Status, string? Verdict);

[CollectionDefinition(Name)]
public sealed class PipelineWorkerTests : ICollectionFixture<PipelineWorkerFixture>
{
    public const string Name = "Pipeline Worker";
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
