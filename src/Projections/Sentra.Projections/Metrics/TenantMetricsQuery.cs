using Microsoft.EntityFrameworkCore;
using Sentra.Contracts;
using Sentra.Projections.Persistence;

namespace Sentra.Projections.Metrics;

/// <summary>Counts a tenant's incident rows into its numbers.</summary>
public sealed class TenantMetricsQuery(ProjectionsDbContext db)
{
    public async Task<TenantMetrics> OfTenantAsync(TenantId tenantId, CancellationToken ct)
    {
        var metrics = db.IncidentMetrics.AsNoTracking().Where(incident => incident.TenantId == tenantId);

        var opened = await metrics.CountAsync(incident => incident.OpenedAt != null, ct);
        var verdicts = await metrics
            .Where(incident => incident.Verdict != null)
            .GroupBy(incident => incident.Verdict!)
            .Select(group => new { Verdict = group.Key, Count = group.Count() })
            .ToDictionaryAsync(counted => counted.Verdict, counted => counted.Count, ct);
        var averageSeconds = await metrics
            .Where(incident => incident.OpenedAt != null && incident.FirstVerdictAt != null)
            .Select(incident => (double?)(incident.FirstVerdictAt!.Value - incident.OpenedAt!.Value).TotalSeconds)
            .AverageAsync(ct);

        return new TenantMetrics(
            opened,
            verdicts.GetValueOrDefault("benign"),
            verdicts.GetValueOrDefault("suspicious"),
            verdicts.GetValueOrDefault("malicious"),
            averageSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null);
    }
}
