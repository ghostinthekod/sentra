using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Sentra.ServiceDefaults;

/// <summary>
/// Lets one host at a time apply its migrations (ADR 0003, ticket 31). Replicas starting together on an empty database
/// otherwise apply the same migration twice: EF Core's own migration lock did not prevent it on PostgreSQL.
/// </summary>
public static class StartupMigration
{
    // One key for all of Sentra: every module's schema is in the one database, and waiting a moment at start costs nothing.
    private const long LockKey = 0x53454E545241; // "SENTRA"

    public static async Task MigrateOneAtATimeAsync(this IHost host, Func<CancellationToken, Task> migrate, CancellationToken ct)
    {
        var database = host.Services.GetRequiredService<IConfiguration>().GetConnectionString("sentra")
            ?? throw new InvalidOperationException("The connection string 'sentra' is missing.");

        // A session lock: held while this connection is open, and released by PostgreSQL if the process dies.
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(ct);
        await AdvisoryLockAsync(connection, "pg_advisory_lock", ct);
        try
        {
            await migrate(ct);
        }
        finally
        {
            await AdvisoryLockAsync(connection, "pg_advisory_unlock", CancellationToken.None);
        }
    }

    private static async Task AdvisoryLockAsync(NpgsqlConnection connection, string function, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand($"SELECT {function}(@key)", connection);
        command.Parameters.AddWithValue("key", LockKey);
        await command.ExecuteNonQueryAsync(ct);
    }
}
