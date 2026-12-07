using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Persistence;

/// <summary>
/// Reads the earlier incidents about an entity. The triage agent, which lives as long as the worker, calls it in the
/// middle of a triage, so each question gets a database context of its own.
/// </summary>
internal sealed class IncidentHistory(IServiceScopeFactory scopes) : IIncidentHistory
{
    /// <summary>Enough to tell a repeat from a first occurrence without filling the model's prompt.</summary>
    private const int Latest = 10;

    public async Task<IReadOnlyList<PastIncident>> EarlierAsync(TenantId tenantId, Entity entity, DateTimeOffset before, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IncidentsDbContext>();
        var incidents = await db.Incidents.AsNoTracking()
            .Where(incident => incident.TenantId == tenantId
                && incident.Entity.Kind == entity.Kind
                && incident.Entity.Id == entity.Id
                && incident.OpenedAt < before)
            .OrderByDescending(incident => incident.OpenedAt)
            .Take(Latest)
            .ToListAsync(ct);
        return [.. incidents.Select(AsPast)];
    }

    private static PastIncident AsPast(Incident incident) =>
        new(
            incident.OpenedAt,
            incident.Status,
            incident.Verdict?.Kind,
            [.. incident.Alerts.OrderBy(alert => alert.OccurredAt).Select(alert => alert.Title)]);
}
