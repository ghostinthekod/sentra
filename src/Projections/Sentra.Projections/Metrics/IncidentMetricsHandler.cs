using Sentra.Contracts;
using Sentra.Projections.Persistence;

namespace Sentra.Projections.Metrics;

/// <summary>
/// Writes each incident fact to the incident's row. Writing a fact twice leaves the row as it was, so the row and the
/// inbox mark need not share a transaction: a fact handled again after a crash between the two changes nothing.
/// </summary>
public sealed class IncidentMetricsHandler(ProjectionsDbContext db, TenantScope tenantScope)
{
    public Task Handle(IncidentOpened opened, CancellationToken ct) =>
        ChangeAsync(opened.TenantId, opened.IncidentId, metrics => metrics.RecordOpening(opened.OpenedAt), ct);

    public Task Handle(IncidentTriaged triaged, CancellationToken ct) =>
        ChangeAsync(triaged.TenantId, triaged.IncidentId, metrics => metrics.RecordVerdict(triaged.Verdict, triaged.TriagedAt), ct);

    private async Task ChangeAsync(TenantId tenantId, Guid incidentId, Action<IncidentMetrics> change, CancellationToken ct)
    {
        tenantScope.Enter(tenantId);
        var metrics = await db.IncidentMetrics.FindAsync([incidentId], ct);
        if (metrics is null)
        {
            metrics = IncidentMetrics.For(tenantId, incidentId);
            db.IncidentMetrics.Add(metrics);
        }

        change(metrics);
        await db.SaveChangesAsync(ct);
    }
}
