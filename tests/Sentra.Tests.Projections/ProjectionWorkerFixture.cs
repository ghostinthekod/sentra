using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Sentra.Contracts;
using Sentra.Projections.Host;
using Sentra.Projections.Metrics;
using Sentra.Projections.Persistence;
using Sentra.Tests.Shared;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using Wolverine;
using Wolverine.Kafka;

namespace Sentra.Tests.Projections;

/// <summary>
/// The Projection Worker running in-process against PostgreSQL and Kafka in containers, and a second small host
/// that stands in for the Pipeline Worker by publishing to <see cref="Topics.Incidents"/> the same way.
/// </summary>
public sealed class ProjectionWorkerFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("confluentinc/cp-kafka:7.9.0").Build();
    private readonly List<IHost> _workers = [];
    private IHost? _pipeline;

    public IHost Worker { get; private set; } = null!;

    /// <summary>A client for the worker's HTTP port that sends no token, as the cluster's probes do.</summary>
    public HttpClient ClusterClient() => WorkerHttp.ClientFor(Worker, accessToken: null);

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await Task.WhenAll(_postgres.StartAsync(ct), _kafka.StartAsync(ct));
        _pipeline = await Host.CreateDefaultBuilder()
            .UseWolverine(options =>
            {
                options.Discovery.DisableConventionalDiscovery();
                options.UseKafka(_kafka.GetBootstrapAddress()).AutoProvision();

                // As the Pipeline Worker creates the topic and publishes to it.
                options.PublishMessage<IncidentOpened>().ToKafkaTopic(Topics.Incidents).Specification(topic => topic.NumPartitions = 12);
                options.PublishMessage<IncidentTriaged>().ToKafkaTopic(Topics.Incidents).Specification(topic => topic.NumPartitions = 12);
                options.PublishMessage<IncidentEscalated>().ToKafkaTopic(Topics.Incidents).Specification(topic => topic.NumPartitions = 12);
            })
            .StartAsync(ct);
        Worker = await StartWorkerAsync(_postgres.GetConnectionString(), "sentra-projections", ct);
    }

    /// <summary>Starts a worker on a database of its own, reading the topics from the start under a new consumer group.</summary>
    public async Task<IHost> StartRebuildAsync(string databaseName, string consumerGroup, CancellationToken ct)
    {
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync(ct);
            await using var create = new NpgsqlCommand($"create database {databaseName}", connection);
            await create.ExecuteNonQueryAsync(ct);
        }

        var database = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = databaseName }.ConnectionString;
        return await StartWorkerAsync(database, consumerGroup, ct);
    }

    private async Task<IHost> StartWorkerAsync(string database, string consumerGroup, CancellationToken ct)
    {
        var worker = ProjectionWorker.Build(
        [
            $"--ConnectionStrings:sentra={database}",
            $"--ConnectionStrings:kafka={_kafka.GetBootstrapAddress()}",
            $"--Projections:ConsumerGroup={consumerGroup}",
            WorkerHttp.AnyFreePort,
        ]);
        await worker.MigrateProjectionsDatabaseAsync(ct);
        await worker.StartAsync(ct);
        _workers.Add(worker);
        return worker;
    }

    /// <summary>Publishes a fact about an incident as the Pipeline Worker does, keyed by tenant and entity.</summary>
    public async Task PublishAsync(object message, TenantId tenantId, string entityKind, string entityId, CancellationToken ct)
    {
        // Wolverine's publish takes no token, so cancellation is honoured before the call.
        ct.ThrowIfCancellationRequested();
        var bus = _pipeline!.Services.GetRequiredService<IMessageBus>();
        await bus.PublishAsync(message, new DeliveryOptions { PartitionKey = EntityPartitionKey.For(tenantId, entityKind, entityId) });
    }

    /// <summary>Reads the tenant's numbers from a worker's read model until they are as expected, and returns the last read.</summary>
    public static async Task<TenantMetrics> MetricsOnceAsync(
        IHost worker, TenantId tenantId, Func<TenantMetrics, bool> expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        TenantMetrics metrics;
        do
        {
            metrics = await MetricsAsync(worker, tenantId, ct);
            if (expected(metrics))
            {
                return metrics;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
        while (DateTime.UtcNow < deadline);

        return metrics;
    }

    public static async Task<TenantMetrics> MetricsAsync(IHost worker, TenantId tenantId, CancellationToken ct)
    {
        await using var scope = worker.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<TenantMetricsQuery>().OfTenantAsync(tenantId, ct);
    }

    /// <summary>Waits until this many messages naming the tenant are set aside by the worker, and returns how many there are.</summary>
    public async Task<long> DeadLettersOnceAsync(TenantId tenantId, long expected, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "select count(*) from wolverine_projections.wolverine_dead_letters where position(convert_to(@tenant, 'UTF8') in body) > 0",
            connection);
        command.Parameters.AddWithValue("tenant", tenantId.Value);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        long count;
        do
        {
            count = (long)(await command.ExecuteScalarAsync(ct))!;
            if (count == expected)
            {
                return count;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
        while (DateTime.UtcNow < deadline);

        return count;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var worker in _workers)
        {
            await worker.StopAsync(CancellationToken.None);
            worker.Dispose();
        }

        if (_pipeline is not null)
        {
            await _pipeline.StopAsync(CancellationToken.None);
            _pipeline.Dispose();
        }

        await _postgres.DisposeAsync();
        await _kafka.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ProjectionWorkerTests : ICollectionFixture<ProjectionWorkerFixture>
{
    public const string Name = "Projection Worker";
}
