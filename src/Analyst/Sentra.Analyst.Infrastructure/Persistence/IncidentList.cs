using Microsoft.EntityFrameworkCore;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Infrastructure.Persistence;

/// <summary>Reads the incidents this module keeps, each with its escalation when it has one.</summary>
internal sealed class IncidentList(AnalystDbContext db) : IIncidentList
{
    public async Task<IReadOnlyList<ListedIncident>> OfTenantAsync(TenantId tenantId, CancellationToken ct)
    {
        var newest = await db.Incidents.AsNoTracking()
            .Where(incident => incident.TenantId == tenantId)
            .OrderByDescending(incident => incident.OpenedAt)
            .Take(IIncidentList.Length)
            .ToListAsync(ct);
        return await ListedAsync(tenantId, newest, ct);
    }

    public async Task<ListedIncident?> FindAsync(TenantId tenantId, IncidentId id, CancellationToken ct)
    {
        var found = await db.Incidents.AsNoTracking()
            .Where(incident => incident.TenantId == tenantId && incident.Id == id)
            .ToListAsync(ct);
        return (await ListedAsync(tenantId, found, ct)).SingleOrDefault();
    }

    private async Task<IReadOnlyList<ListedIncident>> ListedAsync(TenantId tenantId, List<Incident> incidents, CancellationToken ct)
    {
        var ids = incidents.Select(incident => incident.Id).ToList();
        var escalations = await db.Escalations.AsNoTracking()
            .Where(escalation => escalation.TenantId == tenantId && ids.Contains(escalation.IncidentId))
            .ToDictionaryAsync(escalation => escalation.IncidentId, ct);
        return [.. incidents.Select(incident => ListedIncident.Of(incident, escalations.GetValueOrDefault(incident.Id)))];
    }
}
