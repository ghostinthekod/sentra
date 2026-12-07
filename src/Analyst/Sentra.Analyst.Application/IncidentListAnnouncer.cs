using Microsoft.Extensions.Logging;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>
/// Tells the people watching a tenant's incident list that one incident changed. Called after the change is stored.
/// The store is the truth and the telling is a courtesy: when it fails, the list is still right for whoever loads it.
/// </summary>
public sealed partial class IncidentListAnnouncer(IIncidentList list, IIncidentListeners listeners, ILogger<IncidentListAnnouncer> logger)
{
    public async Task AnnounceAsync(TenantId tenantId, IncidentId incidentId, IncidentFact fact, CancellationToken ct)
    {
        try
        {
            // An escalation can exist for an incident whose facts this module never saw: then the list has nothing to show.
            if (await list.FindAsync(tenantId, incidentId, ct) is { } incident)
            {
                await listeners.TellAsync(tenantId, fact, incident, ct);
            }
        }
#pragma warning disable CA1031 // Whatever goes wrong while telling browsers must not fail a message whose change is already stored.
        catch (Exception failure) when (failure is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogNotTold(failure, incidentId.Value, tenantId.Value);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nobody was told that incident {IncidentId} of tenant {TenantId} changed")]
    private partial void LogNotTold(Exception failure, Guid incidentId, string tenantId);
}
