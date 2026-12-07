using Npgsql;
using Sentra.Response.Application;
using Sentra.Response.Domain;
using Sentra.Response.Infrastructure.Persistence;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>Where the simulated executor records what it did, in place of a tenant's real environment.</summary>
internal sealed record SimulatedEnvironment(string ConnectionString);

/// <summary>
/// Stands in for the tenant's environment until a real executor exists: it records what it was asked to do and
/// changes nothing else. It writes on a connection of its own, outside the handler's transaction, because a real
/// environment is changed whether or not the worker then commits. The row per action id is what makes a repeat harmless.
/// </summary>
internal sealed class SimulatedExecutor(SimulatedEnvironment environment, TimeProvider clock) : IResponseActionExecutor
{
    private const string RecordOnce =
        $"""
        insert into {ResponseDbContext.Schema}.simulated_executions (action_id, tenant_id, kind, target_kind, target_id, executed_at)
        values (@action_id, @tenant_id, @kind, @target_kind, @target_id, @executed_at)
        on conflict (action_id) do nothing
        """;

    private const string Report = "Recorded in the simulated environment; nothing outside Sentra was changed.";

    public async Task<ExecutorAnswer> ExecuteAsync(ResponseAction action, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(environment.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(RecordOnce, connection);
        command.Parameters.AddWithValue("action_id", action.Id.Value);
        command.Parameters.AddWithValue("tenant_id", action.TenantId.Value);
        command.Parameters.AddWithValue("kind", action.Kind.ToString());
        command.Parameters.AddWithValue("target_kind", action.Target.Kind.ToString());
        command.Parameters.AddWithValue("target_id", action.Target.Id);
        command.Parameters.AddWithValue("executed_at", clock.GetUtcNow());
        await command.ExecuteNonQueryAsync(ct);
        return ExecutorAnswer.CarriedOut(Report);
    }
}
