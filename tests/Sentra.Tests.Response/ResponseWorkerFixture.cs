using System.Collections.Concurrent;
using Confluent.Kafka;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Sentra.Contracts;
using Sentra.Response.Application;
using Entity = Sentra.Response.Domain.Entity;
using GuardrailPolicy = Sentra.Response.Domain.GuardrailPolicy;
using GuardrailRule = Sentra.Response.Domain.GuardrailRule;
using Sentra.Response.Host;
using Sentra.Response.Infrastructure.Persistence;
using Sentra.Tests.Shared;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using Wolverine;
using Wolverine.Kafka;

namespace Sentra.Tests.Response;

/// <summary>
/// The Response Worker running in-process against PostgreSQL and Kafka in containers, and a second small host
/// that stands in for the Pipeline Worker by publishing <see cref="RequestResponseAction"/> the same way
/// and hears what the worker announces, as another module would.
/// </summary>
public sealed class ResponseWorkerFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("confluentinc/cp-kafka:7.9.0").Build();
    private readonly Announcements _announcements = new();
    private WebApplication? _worker;
    private IHost? _pipeline;

    /// <summary>What the tests stage around the worker's check for an existing action.</summary>
    public Staged Staged { get; } = new();

    /// <summary>What the tests stage around the worker's executor.</summary>
    public StagedExecution StagedExecution { get; } = new();

    /// <summary>The inbox status of the message being handled, right after each commit of the worker.</summary>
    internal InboxAtCommit InboxAtCommit { get; private set; } = null!;

    /// <summary>The instant the worker believes it is: the tests control the clock.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await Task.WhenAll(_postgres.StartAsync(ct), _kafka.StartAsync(ct));
        InboxAtCommit = new InboxAtCommit(_postgres.GetConnectionString(), "wolverine_response");
        _pipeline = await Host.CreateDefaultBuilder()
            .ConfigureServices(services => services.AddSingleton(_announcements))
            .UseWolverine(options =>
            {
                options.Discovery.DisableConventionalDiscovery().IncludeType<AnnouncementHandler>();
                options.UseKafka(_kafka.GetBootstrapAddress())
                    .ConfigureConsumers(consumer =>
                    {
                        consumer.GroupId = "sentra-tests";
                        consumer.AutoOffsetReset = AutoOffsetReset.Earliest;
                    })
                    .AutoProvision();

                // As the Pipeline Worker creates the topic and publishes to it.
                options.PublishMessage<RequestResponseAction>().ToKafkaTopic(Topics.Responses).Specification(topic => topic.NumPartitions = 12);

                // As the Analyst API publishes an analyst's decision.
                options.PublishMessage<ApprovalDecided>().ToKafkaTopic(Topics.Responses);
                // In order, one at a time: the tests assert the order in which announcements reached the topic.
                options.ListenToKafkaTopic(Topics.Responses).Sequential();
            })
            .StartAsync(ct);
        await StartWorkerAsync(ct);
    }

    /// <summary>Starts a worker on the same database and broker, as after a deployment or a crash.</summary>
    public async Task StartWorkerAsync(CancellationToken ct)
    {
        _worker = ResponseWorker.Build(
            [
                $"--ConnectionStrings:sentra={_postgres.GetConnectionString()}", $"--ConnectionStrings:kafka={_kafka.GetBootstrapAddress()}",
                WorkerHttp.AnyFreePort,
                .. TestTokens.Settings.Select(setting => $"--{setting.Key}={setting.Value}"),
            ],
            services =>
            {
                services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, TestTokens.Trust);
                services.AddSingleton<TimeProvider>(new FixedClock(Now));
                services.StageTheRepository(Staged);
                services.StageTheExecutor(StagedExecution);
                services.WatchTheInboxAtCommit(InboxAtCommit);
            });
        await _worker.MigrateResponseDatabaseAsync(ct);
        await _worker.StartAsync(ct);
    }

    /// <summary>A client for the worker's operator endpoints, with this access token, or none.</summary>
    internal HttpClient OperatorClient(string? accessToken) => WorkerHttp.ClientFor(_worker!, accessToken);

    /// <summary>A client for the worker's HTTP port that sends no token, as the cluster's probes do.</summary>
    internal HttpClient ClusterClient() => WorkerHttp.ClientFor(_worker!, accessToken: null);

    public async Task StopWorkerAsync()
    {
        await StopAsync(_worker);
        _worker = null;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(_worker);
        await StopAsync(_pipeline);
        await _postgres.DisposeAsync();
        await _kafka.DisposeAsync();
    }

    /// <summary>Asks for a response action as the Pipeline Worker does, keyed by tenant and entity.</summary>
    public async Task PublishAsync(RequestResponseAction request, CancellationToken ct)
    {
        // Wolverine's publish takes no token, so cancellation is honoured before the call.
        ct.ThrowIfCancellationRequested();
        var bus = _pipeline!.Services.GetRequiredService<IMessageBus>();
        var key = EntityPartitionKey.For(request.TenantId, request.EntityKind, request.EntityId);
        await bus.PublishAsync(request, new DeliveryOptions { PartitionKey = key });
    }

    /// <summary>Publishes an analyst's decision as the Analyst API does, keyed by the tenant and the action's target.</summary>
    public async Task DecideAsync(ApprovalDecided decided, string entityKind, string entityId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var bus = _pipeline!.Services.GetRequiredService<IMessageBus>();
        var key = EntityPartitionKey.For(decided.TenantId, entityKind, entityId);
        await bus.PublishAsync(decided, new DeliveryOptions { PartitionKey = key });
    }

    /// <summary>Gives the tenant a guardrail policy, saved through the worker's own store.</summary>
    public async Task SetPolicyAsync(
        string tenantId, GuardrailRule isolateDevice, GuardrailRule disableUser, IEnumerable<Entity> protectedEntities, CancellationToken ct) =>
        await SetPolicyAsync(tenantId, isolateDevice, disableUser, protectedEntities, GuardrailPolicy.DefaultApprovalTimeLimit, ct);

    public async Task SetPolicyAsync(
        string tenantId, GuardrailRule isolateDevice, GuardrailRule disableUser, IEnumerable<Entity> protectedEntities,
        TimeSpan approvalTimeLimit, CancellationToken ct)
    {
        await using var scope = _worker!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResponseDbContext>();
        db.Policies.Add(new GuardrailPolicy(
            new Sentra.Response.Domain.TenantId(tenantId), isolateDevice, disableUser, protectedEntities,
            approvalTimeLimit));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Runs a query against the worker's own store as it runs while the worker works for this tenant, or for none.</summary>
    internal async Task<T> QueryAsAsync<T>(string? tenantId, Func<ResponseDbContext, Task<T>> query)
    {
        await using var scope = _worker!.Services.CreateAsyncScope();
        if (tenantId is not null)
        {
            scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(new Sentra.Response.Domain.TenantId(tenantId));
        }

        return await query(scope.ServiceProvider.GetRequiredService<ResponseDbContext>());
    }

    /// <summary>Reads the tenant's response actions from the store until there are this many.</summary>
    public async Task<IReadOnlyList<StoredAction>> ActionsOnceAsync(string tenantId, int expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var stored = await ActionsAsync(tenantId, ct);
            if (stored.Count == expected)
            {
                return stored;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"{tenantId} did not have {expected} response action(s) after a minute.");
    }

    /// <summary>Reads the tenant's response actions until one has this status, and returns it.</summary>
    public async Task<StoredAction> ActionOnceAsync(string tenantId, string status, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            if ((await ActionsAsync(tenantId, ct)).FirstOrDefault(action => action.Status == status) is { } found)
            {
                return found;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"{tenantId} had no response action with status {status} after a minute.");
    }

    /// <summary>Waits until the worker has read this action this many times: once for every attempt at changing it.</summary>
    public async Task ReadTimesAsync(Guid actionId, int times, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (Staged.TimesRead(actionId) < times)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Response action {actionId} was not read {times} time(s) after a minute.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        // Time for the last attempt to finish what it does after its read.
        await Task.Delay(TimeSpan.FromSeconds(1), ct);
    }

    /// <summary>What the simulated executor carried out in the tenant's environment.</summary>
    public Task<IReadOnlyList<SimulatedRun>> ExecutionsAsync(string tenantId, CancellationToken ct) =>
        ReadAsync(
            "select action_id, kind, target_kind, target_id from response.simulated_executions where tenant_id = @value order by action_id",
            tenantId,
            reader => new SimulatedRun(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)),
            ct);

    /// <summary>The audit log of one response action, in the order its entries were added.</summary>
    public Task<IReadOnlyList<AuditLine>> AuditLogAsync(Guid actionId, CancellationToken ct) =>
        ReadAsync(
            "select tenant_id, step, actor, detail, at from response.audit_entries where action_id = @value order by id",
            actionId,
            reader => new AuditLine(
                reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetFieldValue<DateTimeOffset>(4)),
            ct);

    private async Task<IReadOnlyList<T>> ReadAsync<T>(string sql, object value, Func<NpgsqlDataReader, T> row, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("value", value);
        var rows = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(row(reader));
        }

        return rows;
    }

    /// <summary>Sends a command to the worker's own queue, as the worker does when it schedules one.</summary>
    public async Task SendToWorkerAsync(object command, CancellationToken ct)
    {
        // Wolverine's publish takes no token, so cancellation is honoured before the call.
        ct.ThrowIfCancellationRequested();
        await _worker!.Services.GetRequiredService<IMessageBus>().PublishAsync(command);
    }

    /// <summary>
    /// Moves the held action on in the store without the worker, as a timeout or a decision handled on another
    /// thread would: the status changes and the version moves on.
    /// </summary>
    public async Task SettleBehindTheWorkersBackAsync(Guid actionId, string status, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "update response.response_actions set status = @status, version = version + 1 where id = @id", connection);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("id", actionId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<StoredAction>> ActionsAsync(string tenantId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            """
            select id, incident_id, kind, target_kind, target_id, status, decision_outcome, decision_reason, requested_at
            from response.response_actions where tenant_id = @tenant order by requested_at, id
            """,
            connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        var stored = new List<StoredAction>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            stored.Add(new StoredAction(
                reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
                reader.GetString(5), reader.GetString(6), reader.GetString(7), reader.GetFieldValue<DateTimeOffset>(8)));
        }

        return stored;
    }

    /// <summary>
    /// Every announcement about this action that reached the topic. Waits for the first, then long enough
    /// for a second one, which there must never be, to show up.
    /// </summary>
    public async Task<IReadOnlyList<object>> AnnouncementsAsync(Guid actionId, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (_announcements.Of(actionId).Count == 0)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"No announcement about response action {actionId} after a minute.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        await Task.Delay(TimeSpan.FromSeconds(3), ct);
        return _announcements.Of(actionId);
    }

    /// <summary>
    /// Every announcement about this action, once there are this many. Then waits long enough for one more,
    /// which the caller does not expect, to show up.
    /// </summary>
    public async Task<IReadOnlyList<object>> AnnouncementsOnceAsync(Guid actionId, int expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (_announcements.Of(actionId).Count < expected)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Fewer than {expected} announcement(s) about response action {actionId} after a minute.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        await Task.Delay(TimeSpan.FromSeconds(3), ct);
        return _announcements.Of(actionId);
    }

    /// <summary>How many messages naming this tenant the worker gave up on and set aside.</summary>
    public async Task<long> CountDeadLettersAsync(string tenantId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "select count(*) from wolverine_response.wolverine_dead_letters where position(convert_to(@tenant, 'UTF8') in body) > 0", connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Waits until this many messages naming the tenant are set aside.</summary>
    public async Task DeadLettersOnceAsync(string tenantId, long expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (await CountDeadLettersAsync(tenantId, ct) != expected)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"{tenantId} did not have {expected} dead letter(s) after a minute.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
    }

    private static async Task StopAsync(IHost? host)
    {
        if (host is not null)
        {
            await host.StopAsync(CancellationToken.None);
            host.Dispose();
        }
    }
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>A response action as the worker stored it.</summary>
public sealed record StoredAction(
    Guid Id, Guid IncidentId, string Kind, string TargetKind, string TargetId, string Status, string DecisionOutcome, string DecisionReason,
    DateTimeOffset RequestedAt);

/// <summary>What the simulated executor recorded it was asked to do.</summary>
public sealed record SimulatedRun(Guid ActionId, string Kind, string TargetKind, string TargetId);

/// <summary>One entry of the audit log as the worker stored it.</summary>
public sealed record AuditLine(string TenantId, string Step, string Actor, string Detail, DateTimeOffset At);

/// <summary>What the worker announced on the topic, duplicates included.</summary>
public sealed class Announcements
{
    private readonly ConcurrentQueue<(Guid ActionId, object Message)> _heard = new();

    public void Add(Guid actionId, object message) => _heard.Enqueue((actionId, message));

    public IReadOnlyList<object> Of(Guid actionId) => [.. _heard.Where(heard => heard.ActionId == actionId).Select(heard => heard.Message)];
}

public sealed class AnnouncementHandler(Announcements announcements)
{
    public void Handle(ResponseActionApproved message) => announcements.Add(message.ActionId, message);

    public void Handle(ResponseActionBlocked message) => announcements.Add(message.ActionId, message);

    public void Handle(ResponseActionHeld message) => announcements.Add(message.ActionId, message);

    public void Handle(ResponseActionExpired message) => announcements.Add(message.ActionId, message);

    public void Handle(ResponseActionExecuted message) => announcements.Add(message.ActionId, message);

    public void Handle(ResponseActionFailed message) => announcements.Add(message.ActionId, message);
}

[CollectionDefinition(Name)]
public sealed class ResponseWorkerTests : ICollectionFixture<ResponseWorkerFixture>
{
    public const string Name = "Response Worker";
}
