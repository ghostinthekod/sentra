using System.Collections.Frozen;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>
/// Where a browser with an incident list open listens for changes. A connection watches one tenant at a time
/// and is told each fact that changed one of its incidents, named after the fact, with the incident as listed from now on.
/// </summary>
internal sealed class IncidentsHub(IAuthorizationService authorization) : TenantHub(authorization)
{
    public const string Path = "/hubs/incidents";

    // Written out, so that renaming a member of the enum does not change what browsers listen for.
    private static readonly FrozenDictionary<IncidentFact, string> Messages = new Dictionary<IncidentFact, string>
    {
        [IncidentFact.IncidentOpened] = "IncidentOpened",
        [IncidentFact.AlertJoinedIncident] = "AlertJoinedIncident",
        [IncidentFact.IncidentTriaged] = "IncidentTriaged",
        [IncidentFact.IncidentAutoResolved] = "IncidentAutoResolved",
        [IncidentFact.IncidentEscalated] = "IncidentEscalated",
        [IncidentFact.EscalationClosed] = "EscalationClosed",
    }.ToFrozenDictionary();

    /// <summary>The name of the message a browser receives for a fact: the name the fact has between modules.</summary>
    public static string MessageFor(IncidentFact fact) => Messages[fact];
}

/// <summary>Tells the browsers that watch a tenant through the hub.</summary>
internal sealed class SignalRIncidentListeners(IHubContext<IncidentsHub> hub) : IIncidentListeners
{
    public Task TellAsync(TenantId tenantId, IncidentFact fact, ListedIncident incident, CancellationToken ct) =>
        hub.Clients.Group(tenantId.Value).SendAsync(IncidentsHub.MessageFor(fact), IncidentResponse.Of(incident), ct);
}
