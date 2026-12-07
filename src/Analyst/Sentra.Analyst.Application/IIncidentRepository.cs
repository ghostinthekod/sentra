using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

public interface IIncidentRepository
{
    /// <summary>The tenant's incident as this module keeps it, to change it. Null when the module has not heard of it.</summary>
    Task<Incident?> FindAsync(TenantId tenantId, IncidentId id, CancellationToken ct);

    void Add(Incident incident);
}
