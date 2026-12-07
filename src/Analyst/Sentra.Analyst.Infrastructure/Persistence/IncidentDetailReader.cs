using Microsoft.EntityFrameworkCore;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Infrastructure.Persistence;

/// <summary>Reads one incident this module keeps, with its escalation when it has one.</summary>
internal sealed class IncidentDetailReader(AnalystDbContext db) : IIncidentDetail
{
    public async Task<IncidentDetail?> FindAsync(TenantId tenantId, IncidentId id, CancellationToken ct)
    {
        var incident = await db.Incidents.AsNoTracking()
            .SingleOrDefaultAsync(kept => kept.TenantId == tenantId && kept.Id == id, ct);
        if (incident is null)
        {
            return null;
        }

        var escalation = await db.Escalations.AsNoTracking()
            .SingleOrDefaultAsync(opened => opened.TenantId == tenantId && opened.IncidentId == id, ct);
        return IncidentDetail.Of(incident, escalation);
    }
}
