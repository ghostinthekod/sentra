using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Tests.Analyst;

/// <summary>The tenants whose browsers cannot be told of a change, as when the hub fails, and how often that was tried.</summary>
public sealed class UnreachableListeners
{
    private readonly ConcurrentDictionary<string, int> _timesTried = new();

    public void NobodyHears(string tenantId) => _timesTried[tenantId] = 0;

    public int TimesTried(string tenantId) => _timesTried.GetValueOrDefault(tenantId);

    public void ThrowIfUnreachable(TenantId tenantId)
    {
        if (_timesTried.ContainsKey(tenantId.Value))
        {
            _timesTried.AddOrUpdate(tenantId.Value, 1, (_, times) => times + 1);
            throw new InvalidOperationException($"Staged failure: the browsers of {tenantId.Value} cannot be told.");
        }
    }
}

/// <summary>The API's own way of telling browsers, which fails for the tenants a test made unreachable.</summary>
internal sealed class StagedListeners(IIncidentListeners inner, UnreachableListeners unreachable) : IIncidentListeners
{
    public Task TellAsync(TenantId tenantId, IncidentFact fact, Sentra.Analyst.Application.ListedIncident incident, CancellationToken ct)
    {
        unreachable.ThrowIfUnreachable(tenantId);
        return inner.TellAsync(tenantId, fact, incident, ct);
    }
}

/// <summary>The API's own way of telling browsers of held actions, which fails for the tenants a test made unreachable.</summary>
internal sealed class StagedHeldActionListeners(IHeldActionListeners inner, UnreachableListeners unreachable) : IHeldActionListeners
{
    public Task TellAsync(TenantId tenantId, Sentra.Analyst.Application.ListedHeldAction action, CancellationToken ct)
    {
        unreachable.ThrowIfUnreachable(tenantId);
        return inner.TellAsync(tenantId, action, ct);
    }
}

internal static class StagedListenersRegistration
{
    /// <summary>Wraps the API's own listeners, whatever class they are.</summary>
    public static void StageTheListeners(this IServiceCollection services, UnreachableListeners unreachable)
    {
        var listeners = services.Single(service => service.ServiceType == typeof(IIncidentListeners)).ImplementationType!;
        services.AddSingleton(listeners);
        services.AddSingleton<IIncidentListeners>(
            provider => new StagedListeners((IIncidentListeners)provider.GetRequiredService(listeners), unreachable));

        var heldActionListeners = services.Single(service => service.ServiceType == typeof(IHeldActionListeners)).ImplementationType!;
        services.AddSingleton(heldActionListeners);
        services.AddSingleton<IHeldActionListeners>(
            provider => new StagedHeldActionListeners((IHeldActionListeners)provider.GetRequiredService(heldActionListeners), unreachable));
    }
}
