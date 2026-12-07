using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Sentra.ServiceDefaults;

/// <summary>Ready only while the database answers: every Sentra host stores before it sends (ADR 0002's outbox).</summary>
internal sealed class DatabaseHealthCheck(string connectionString) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (NpgsqlException unreachable)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "The database does not answer.", unreachable);
        }
    }
}
