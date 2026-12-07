using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Response.Application;
using Sentra.Response.Domain;

namespace Sentra.Tests.Response;

/// <summary>
/// What a test stages around the worker's check for an existing action, per incident, and how often the worker
/// made that check: once for every attempt at handling a request.
/// </summary>
public sealed class Staged
{
    private readonly ConcurrentDictionary<Guid, int> _timesChecked = new();

    private readonly ConcurrentDictionary<Guid, bool> _blindSpots = new();

    private readonly ConcurrentDictionary<Guid, bool> _broken = new();

    private readonly ConcurrentDictionary<Guid, int> _timesRead = new();

    private readonly ConcurrentDictionary<Guid, Func<Task>> _rivalMoves = new();

    /// <summary>
    /// The next check answers "none". Two replicas handling requests of one incident at once cannot be staged
    /// with one host; this puts the loser in the same place: it has checked, seen nothing, and the winner's row
    /// is there when it saves.
    /// </summary>
    public void MissTheNextCheckFor(Guid incidentId) => _blindSpots[incidentId] = true;

    /// <summary>Every check fails, as when the store is unreachable.</summary>
    public void Break(Guid incidentId) => _broken[incidentId] = true;

    /// <summary>The checks for this incident work again, as once the store is back.</summary>
    public void Fix(Guid incidentId) => _broken.TryRemove(incidentId, out _);

    /// <summary>
    /// Runs the move right after the worker has next read this action, before the worker saves: the way a decision
    /// and a timeout handled at the same moment meet, staged so that it happens every time.
    /// </summary>
    public void AfterTheNextReadOf(Guid actionId, Func<Task> rivalMove) => _rivalMoves[actionId] = rivalMove;

    /// <summary>How often the worker read this action to change it.</summary>
    public int TimesRead(Guid actionId) => _timesRead.GetValueOrDefault(actionId);

    internal Task CountReadAndMoveAsync(ResponseActionId actionId)
    {
        _timesRead.AddOrUpdate(actionId.Value, 1, (_, times) => times + 1);
        return _rivalMoves.TryRemove(actionId.Value, out var move) ? move() : Task.CompletedTask;
    }

    public int TimesChecked(Guid incidentId) => _timesChecked.GetValueOrDefault(incidentId);

    internal bool CheckAndTakeBlindSpot(IncidentId incidentId)
    {
        _timesChecked.AddOrUpdate(incidentId.Value, 1, (_, times) => times + 1);
        if (_broken.ContainsKey(incidentId.Value))
        {
            throw new InvalidOperationException($"Staged failure for incident {incidentId.Value}");
        }

        return _blindSpots.TryRemove(incidentId.Value, out _);
    }
}

internal sealed class StagedRepository(IResponseActionRepository inner, Staged staged) : IResponseActionRepository
{
    public async Task<bool> ExistsForAsync(TenantId tenantId, IncidentId incidentId, CancellationToken ct) =>
        !staged.CheckAndTakeBlindSpot(incidentId) && await inner.ExistsForAsync(tenantId, incidentId, ct);

    public async Task<ResponseAction?> FindAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct)
    {
        var read = await inner.FindAsync(tenantId, id, ct);
        await staged.CountReadAndMoveAsync(id);
        return read;
    }

    public void Add(ResponseAction action) => inner.Add(action);
}

internal static class StagedRegistration
{
    /// <summary>Wraps the worker's own executor, whatever class that is.</summary>
    public static void StageTheExecutor(this IServiceCollection services, StagedExecution staged)
    {
        // The one the handler gets: the executors chosen per kind of action are registered by key behind it.
        var executor = services.Single(service => service.ServiceType == typeof(IResponseActionExecutor) && !service.IsKeyedService)
            .ImplementationType!;
        services.AddScoped(executor);
        services.AddScoped<IResponseActionExecutor>(
            provider => new StagedExecutor((IResponseActionExecutor)provider.GetRequiredService(executor), staged));
    }

    /// <summary>Wraps the worker's own repository, whatever class that is.</summary>
    public static void StageTheRepository(this IServiceCollection services, Staged staged)
    {
        var repository = services.Single(service => service.ServiceType == typeof(IResponseActionRepository)).ImplementationType!;
        services.AddScoped(repository);
        services.AddScoped<IResponseActionRepository>(
            provider => new StagedRepository((IResponseActionRepository)provider.GetRequiredService(repository), staged));
    }
}
