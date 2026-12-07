using Microsoft.EntityFrameworkCore;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Infrastructure.Persistence;

internal sealed class IncidentRepository(AnalystDbContext db) : IIncidentRepository
{
    public Task<Incident?> FindAsync(TenantId tenantId, IncidentId id, CancellationToken ct) =>
        db.Incidents.SingleOrDefaultAsync(incident => incident.TenantId == tenantId && incident.Id == id, ct);

    public void Add(Incident incident) => db.Incidents.Add(incident);
}
