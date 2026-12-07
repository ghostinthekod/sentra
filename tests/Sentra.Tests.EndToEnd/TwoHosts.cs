using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using Sentra.Incidents.Host;
using Sentra.Incidents.Infrastructure.Persistence;
using Sentra.Ingestion.Alerts;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;

namespace Sentra.Tests.EndToEnd;

/// <summary>
/// The Ingestion API and the Pipeline Worker in one process, against PostgreSQL and Kafka in containers,
/// with the telemetry each host exports collected in memory.
/// </summary>
public sealed class TwoHosts : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("confluentinc/cp-kafka:7.9.0").Build();
    private WebApplicationFactory<PostAlertRequest>? _ingestion;
    private IHost? _worker;

    public HttpClient IngestionApi { get; private set; } = null!;

    /// <summary>Every span either host exported. Both hosts share the process, so a span can appear twice.</summary>
    public ConcurrentQueue<Activity> Spans { get; } = new();

    public ConcurrentQueue<ExportedLog> IngestionLogs { get; } = new();

    public ConcurrentQueue<ExportedLog> WorkerLogs { get; } = new();

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await Task.WhenAll(_postgres.StartAsync(ct), _kafka.StartAsync(ct));

        _ingestion = new WebApplicationFactory<PostAlertRequest>().WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:sentra", _postgres.GetConnectionString());
            host.UseSetting("ConnectionStrings:kafka", _kafka.GetBootstrapAddress());

            // These tests follow an alert through the pipeline; who may post it is the Ingestion tests' concern (ADR 0024).
            host.UseSetting("Authentication:Enabled", "false");
            host.ConfigureTestServices(services => CollectTelemetry(services, IngestionLogs));
        });
        IngestionApi = _ingestion.CreateClient();

        _worker = PipelineWorker.Build(
            [
                $"--ConnectionStrings:sentra={_postgres.GetConnectionString()}",
                $"--ConnectionStrings:kafka={_kafka.GetBootstrapAddress()}",
                "--Incidents:Triage:SettleDelay=00:00:02",
                "--Incidents:Triage:Engine=Rules",
                "--Incidents:Triage:Model:Provider=Ollama",
                "--Incidents:Triage:Claude:ApiKey=",

                // The worker's operator port (ADR 0026) is not what these tests are about: any free port, no sign-in.
                "--urls=http://127.0.0.1:0",
                "--Authentication:Enabled=false",
            ],
            services => CollectTelemetry(services, WorkerLogs));
        await _worker.MigrateIncidentsDatabaseAsync(ct);
        await _worker.StartAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        IngestionApi.Dispose();
        if (_ingestion is not null)
        {
            await _ingestion.DisposeAsync();
        }

        if (_worker is not null)
        {
            await _worker.StopAsync(CancellationToken.None);
            _worker.Dispose();
        }

        await _postgres.DisposeAsync();
        await _kafka.DisposeAsync();
    }

    /// <summary>Waits until the tenant has an incident with a verdict.</summary>
    public async Task WaitForVerdictAsync(string tenantId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "select count(*) from incidents.incidents where tenant_id = @tenant and verdict_kind is not null", connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            if ((long)(await command.ExecuteScalarAsync(ct))! > 0)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"{tenantId} had no triaged incident after a minute.");
    }

    /// <summary>Waits for telemetry, which a host writes a moment after the work it describes is committed.</summary>
    public static async Task<T> WaitForAsync<T>(Func<T?> find, string what, CancellationToken ct)
        where T : class
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (find() is { } found)
            {
                return found;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        }

        throw new TimeoutException($"{what} did not appear within 30 seconds.");
    }

    private void CollectTelemetry(IServiceCollection services, ConcurrentQueue<ExportedLog> logs)
    {
        services.AddOpenTelemetry().WithTracing(tracing => tracing.AddProcessor(new CollectingProcessor(Spans)));
        services.Configure<OpenTelemetryLoggerOptions>(logging => logging.AddProcessor(new CollectingLogProcessor(logs)));
    }

    private sealed class CollectingProcessor(ConcurrentQueue<Activity> spans) : OpenTelemetry.BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data) => spans.Enqueue(data);
    }

    // A log record is reused by the SDK after export, so what the tests need is copied out here.
    private sealed class CollectingLogProcessor(ConcurrentQueue<ExportedLog> logs) : OpenTelemetry.BaseProcessor<LogRecord>
    {
        public override void OnEnd(LogRecord data) =>
            logs.Enqueue(new ExportedLog(
                data.CategoryName ?? string.Empty,
                data.FormattedMessage ?? string.Empty,
                data.TraceId,
                (data.Attributes ?? []).ToDictionary(attribute => attribute.Key, attribute => attribute.Value?.ToString())));
    }
}

public sealed record ExportedLog(string Category, string Message, ActivityTraceId TraceId, IReadOnlyDictionary<string, string?> Attributes);
