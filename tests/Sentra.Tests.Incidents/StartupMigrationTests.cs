using Microsoft.Extensions.Hosting;
using Npgsql;
using Sentra.Incidents.Infrastructure.Persistence;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.Incidents;

/// <summary>
/// Ticket 31, ADR 0003: replicas of a worker start together on a new cluster, and each applies the module's migrations
/// before it runs. They must not trip over each other.
/// </summary>
[Collection(PipelineWorkerTests.Name)]
public sealed class StartupMigrationTests(PipelineWorkerFixture worker)
{
    private const int Replicas = 8;

    // The race shows only sometimes in one round; several rounds on fresh databases make a miss unlikely.
    private const int Rounds = 3;

    [Fact]
    public async Task Replicas_starting_together_on_an_empty_database_all_migrate_and_start()
    {
        for (var round = 0; round < Rounds; round++)
        {
            await ReplicasStartTogetherAsync(TestContext.Current.CancellationToken);
        }
    }

    private async Task ReplicasStartTogetherAsync(CancellationToken ct)
    {
        var database = await worker.EmptyDatabaseAsync(ct);
        var replicas = Enumerable.Range(0, Replicas)
            .Select(_ => worker.BuildWorker(
                PipelineWorkerFixture.Window, PipelineWorkerFixture.SettleDelay, settings: $"--ConnectionStrings:sentra={database}"))
            .ToList();

        try
        {
            // As Program.cs does, on every replica at the same moment.
            await Task.WhenAll(replicas.Select(async replica =>
            {
                await replica.MigrateOneAtATimeAsync(replica.MigrateIncidentsDatabaseAsync, ct);
                await replica.StartAsync(ct);
            }));

            Assert.Equal(await MigrationCountAsync(worker.DatabaseConnectionString, ct), await MigrationCountAsync(database, ct));
        }
        finally
        {
            await Task.WhenAll(replicas.Select(replica => replica.StopAsync(CancellationToken.None)));
            replicas.ForEach(replica => replica.Dispose());
        }
    }

    private static async Task<long> MigrationCountAsync(string database, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(ct);
        await using var count = new NpgsqlCommand("""SELECT count(*) FROM incidents."__EFMigrationsHistory" """, connection);
        return (long)(await count.ExecuteScalarAsync(ct))!;
    }
}
