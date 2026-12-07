using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

public interface IIncidentRepository
{
    /// <summary>
    /// The entity's incident in the tenant that opened last at or before the given moment, ready to be changed.
    /// It is the only incident that can hold an alert received at that moment; the incident itself decides.
    /// </summary>
    Task<Incident?> FindOpenedAtOrBeforeAsync(TenantId tenantId, Entity entity, DateTimeOffset moment, CancellationToken ct);

    /// <summary>The tenant's incident with this id, ready to be changed.</summary>
    Task<Incident?> FindAsync(TenantId tenantId, IncidentId id, CancellationToken ct);

    void Add(Incident incident);
}
