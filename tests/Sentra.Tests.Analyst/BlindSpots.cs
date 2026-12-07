using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Tests.Analyst;

/// <summary>
/// The incidents whose next check for an existing escalation answers "none". Two replicas handling the same
/// announcement at once cannot be staged with one host; this puts the loser in the same place: it has checked,
/// seen nothing, and the winner's row is there when it saves.
/// </summary>
public sealed class BlindSpots
{
    private readonly ConcurrentDictionary<Guid, bool> _incidents = new();

    public void Add(Guid incidentId) => _incidents[incidentId] = true;

    public bool TakeFor(IncidentId incidentId) => _incidents.TryRemove(incidentId.Value, out _);

    /// <summary>The same for the check whether a held action is known, by the action's id.</summary>
    public bool TakeFor(ResponseActionId actionId) => _incidents.TryRemove(actionId.Value, out _);
}

/// <summary>
/// The incidents whose announcement cannot be handled, as when the store is unreachable, until the test fixes the cause.
/// </summary>
public sealed class Faults
{
    private readonly ConcurrentDictionary<Guid, int> _timesFailed = new();

    private readonly ConcurrentDictionary<Guid, bool> _forGood = new();

    /// <summary>A failure that may pass, as when the store is away for a moment.</summary>
    public void Break(Guid incidentId) => _timesFailed[incidentId] = 0;

    /// <summary>A failure that trying again cannot cure, as a message that breaks the contract.</summary>
    public void BreakForGood(Guid incidentId)
    {
        _forGood[incidentId] = true;
        Break(incidentId);
    }

    public void Fix(Guid incidentId) => _timesFailed.TryRemove(incidentId, out _);

    public int TimesFailed(Guid incidentId) => _timesFailed.GetValueOrDefault(incidentId);

    public void ThrowIfBroken(IncidentId incidentId)
    {
        if (_timesFailed.ContainsKey(incidentId.Value))
        {
            _timesFailed.AddOrUpdate(incidentId.Value, 1, (_, times) => times + 1);
            var reason = $"Staged failure for incident {incidentId.Value}";
            throw _forGood.ContainsKey(incidentId.Value) ? new ArgumentOutOfRangeException(null, reason) : new InvalidOperationException(reason);
        }
    }
}

/// <summary>
/// What someone else does to an escalation right after the API's next request has read it: the way two requests
/// at the same moment meet, staged so that it happens every time.
/// </summary>
public sealed class Rivals
{
    private readonly ConcurrentDictionary<Guid, Func<Task>> _moves = new();

    public void After(Guid escalationId, Func<Task> move) => _moves[escalationId] = move;

    public Task MoveAfterReadOfAsync(EscalationId id) => MoveAfterReadOfAsync(id.Value);

    public Task MoveAfterReadOfAsync(Guid id) => _moves.TryRemove(id, out var move) ? move() : Task.CompletedTask;
}

internal sealed class StagedRepository(IEscalationRepository inner, BlindSpots blindSpots, Rivals rivals, Faults faults) : IEscalationRepository
{
    public async Task<bool> ExistsForAsync(TenantId tenantId, IncidentId incidentId, CancellationToken ct)
    {
        faults.ThrowIfBroken(incidentId);
        return !blindSpots.TakeFor(incidentId) && await inner.ExistsForAsync(tenantId, incidentId, ct);
    }

    public async Task<Escalation?> FindAsync(TenantId tenantId, EscalationId id, CancellationToken ct)
    {
        var read = await inner.FindAsync(tenantId, id, ct);
        await rivals.MoveAfterReadOfAsync(id);
        return read;
    }

    public Task RefreshAsync(Escalation escalation, CancellationToken ct) => inner.RefreshAsync(escalation, ct);

    public void Add(Escalation escalation) => inner.Add(escalation);
}

internal sealed class StagedHeldActionRepository(IHeldResponseActionRepository inner, BlindSpots blindSpots, Rivals rivals)
    : IHeldResponseActionRepository
{
    public async Task<bool> ExistsAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct) =>
        !blindSpots.TakeFor(id) && await inner.ExistsAsync(tenantId, id, ct);

    public async Task<HeldResponseAction?> FindAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct)
    {
        var read = await inner.FindAsync(tenantId, id, ct);
        await rivals.MoveAfterReadOfAsync(id.Value);
        return read;
    }

    public Task RefreshAsync(HeldResponseAction held, CancellationToken ct) => inner.RefreshAsync(held, ct);

    public void Add(HeldResponseAction held) => inner.Add(held);
}

internal static class StagedRepositoryRegistration
{
    /// <summary>Wraps the API's own repositories, whatever classes they are.</summary>
    public static void StageTheRepository(this IServiceCollection services, BlindSpots blindSpots, Rivals rivals, Faults faults)
    {
        var repository = services.Single(service => service.ServiceType == typeof(IEscalationRepository)).ImplementationType!;
        services.AddScoped(repository);
        services.AddScoped<IEscalationRepository>(
            provider => new StagedRepository((IEscalationRepository)provider.GetRequiredService(repository), blindSpots, rivals, faults));

        var heldActions = services.Single(service => service.ServiceType == typeof(IHeldResponseActionRepository)).ImplementationType!;
        services.AddScoped(heldActions);
        services.AddScoped<IHeldResponseActionRepository>(
            provider => new StagedHeldActionRepository((IHeldResponseActionRepository)provider.GetRequiredService(heldActions), blindSpots, rivals));
    }
}
