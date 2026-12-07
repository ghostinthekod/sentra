using Confluent.Kafka;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sentra.Tests.Shared;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;

namespace Sentra.Tests.Ingestion;

/// <summary>The Ingestion API running in-process against PostgreSQL and Kafka in containers.</summary>
public sealed class IngestionApi : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("confluentinc/cp-kafka:7.9.0").Build();
    private WebApplicationFactory<Program>? _factory;

    /// <summary>The instant the API believes it is: the tests control the clock.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 12, 4, 9, 30, 0, TimeSpan.Zero);

    public HttpClient Client { get; private set; } = null!;

    public IServiceProvider Services => _factory!.Services;

    /// <summary>A client that sends no token, as the cluster's probes do.</summary>
    public HttpClient AnonymousClient() => _factory!.CreateClient();

    public string KafkaBootstrapServers => _kafka.GetBootstrapAddress();

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await Task.WhenAll(_postgres.StartAsync(ct), _kafka.StartAsync(ct));
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:sentra", _postgres.GetConnectionString());
            host.UseSetting("ConnectionStrings:kafka", _kafka.GetBootstrapAddress());
            foreach (var (key, value) in TestTokens.Settings)
            {
                host.UseSetting(key, value);
            }

            host.ConfigureTestServices(services => services
                .AddSingleton<TimeProvider>(new FixedClock(Now))
                .Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, TestTokens.Trust));
        });
        Client = _factory.CreateDefaultClient(new TenantOfTheRouteTokens());
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _postgres.DisposeAsync();
        await _kafka.DisposeAsync();
    }

    /// <summary>Reads a topic from the start with a plain Kafka client and returns the records whose value contains the text.</summary>
    public List<ConsumeResult<string, string>> RecordsContaining(string topic, string text, TimeSpan readFor)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = _kafka.GetBootstrapAddress(),
            GroupId = $"test-reader-{Guid.NewGuid()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            AllowAutoCreateTopics = true,
        };
        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(topic);
        var found = new List<ConsumeResult<string, string>>();
        var deadline = DateTime.UtcNow + readFor;
        while (DateTime.UtcNow < deadline)
        {
            var record = consumer.Consume(TimeSpan.FromMilliseconds(500));
            if (record?.Message.Value.Contains(text, StringComparison.Ordinal) == true)
            {
                found.Add(record);
            }
        }

        return found;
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

    /// <summary>A handler that sends requests straight to the in-process API without a token, for a caller that builds its own client.</summary>
    public HttpMessageHandler CreateHandler() => _factory!.Server.CreateHandler();

    public async Task<IReadOnlyDictionary<string, DateTimeOffset>> OccurredAtOfStoredAlertsAsync(string tenantId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "select source_alert_id, occurred_at from ingestion.alerts where tenant_id = @tenant", connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var occurredAt = new Dictionary<string, DateTimeOffset>();
        while (await reader.ReadAsync(ct))
        {
            occurredAt[reader.GetString(0)] = await reader.GetFieldValueAsync<DateTimeOffset>(1, ct);
        }

        return occurredAt;
    }

    public async Task<long> CountStoredAlertsAsync(string tenantId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select count(*) from ingestion.alerts where tenant_id = @tenant", connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    public async Task<IReadOnlyList<string>> TenantsOfStoredAlertsAsync(string sourceAlertId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "select tenant_id from ingestion.alerts where source_alert_id = @id", connection);
        command.Parameters.AddWithValue("id", sourceAlertId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var tenants = new List<string>();
        while (await reader.ReadAsync(ct))
        {
            tenants.Add(reader.GetString(0));
        }

        return tenants;
    }
}
