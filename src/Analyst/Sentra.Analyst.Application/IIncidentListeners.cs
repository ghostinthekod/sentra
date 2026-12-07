using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>The people who have a tenant's incident list open right now.</summary>
public interface IIncidentListeners
{
    /// <summary>Tells those watching the tenant which fact changed the incident, and what it looks like now.</summary>
    Task TellAsync(TenantId tenantId, IncidentFact fact, ListedIncident incident, CancellationToken ct);
}
