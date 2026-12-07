using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>
/// An incident as a person reads it after opening it: as listed, with its alerts oldest first, the reasons of its
/// latest verdict, the trail that led to it and who decided.
/// </summary>
public sealed record IncidentDetail(
    ListedIncident Listed, IReadOnlyList<IncidentAlert> Alerts, IReadOnlyList<string> Reasons, IReadOnlyList<Lookup> Trail,
    TriageDecider? DecidedBy)
{
    public static IncidentDetail Of(Incident incident, Escalation? escalation) =>
        new(ListedIncident.Of(incident, escalation), incident.Alerts, incident.Reasons, incident.Trail, incident.DecidedBy);
}

/// <summary>The detail of one incident of a tenant.</summary>
public interface IIncidentDetail
{
    /// <summary>The incident's detail. Null when the tenant has no such incident.</summary>
    Task<IncidentDetail?> FindAsync(TenantId tenantId, IncidentId id, CancellationToken ct);
}
