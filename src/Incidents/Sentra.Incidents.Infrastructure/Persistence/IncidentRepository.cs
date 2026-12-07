using Microsoft.EntityFrameworkCore;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Persistence;

internal sealed class IncidentRepository(IncidentsDbContext db) : IIncidentRepository
{
    // Tracked on purpose: the caller changes the incident and commits it.
    public Task<Incident?> FindOpenedAtOrBeforeAsync(TenantId tenantId, Entity entity, DateTimeOffset moment, CancellationToken ct) =>
        db.Incidents
            .Where(incident => incident.TenantId == tenantId
                && incident.Entity.Kind == entity.Kind
                && incident.Entity.Id == entity.Id
                && incident.OpenedAt <= moment)
            .OrderByDescending(incident => incident.OpenedAt)
            .FirstOrDefaultAsync(ct);

    public Task<Incident?> FindAsync(TenantId tenantId, IncidentId id, CancellationToken ct) =>
        db.Incidents.FirstOrDefaultAsync(incident => incident.TenantId == tenantId && incident.Id == id, ct);

    public void Add(Incident incident) => db.Incidents.Add(incident);
}
