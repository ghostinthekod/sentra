using Microsoft.EntityFrameworkCore;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Infrastructure.Persistence;

internal sealed class OpenEscalations(AnalystDbContext db) : IOpenEscalations
{
    public async Task<IReadOnlyList<OpenEscalation>> OfTenantAsync(TenantId tenantId, CancellationToken ct)
    {
        var open = await db.Escalations.AsNoTracking()
            .Where(escalation => escalation.TenantId == tenantId && escalation.Status == EscalationStatus.Open)
            .OrderByDescending(escalation => escalation.EscalatedAt)
            .ToListAsync(ct);
        return [.. open.Select(escalation => new OpenEscalation(
            escalation.Id.Value, escalation.IncidentId.Value, escalation.Entity.Kind, escalation.Entity.Id,
            escalation.Confidence, escalation.Reasons, escalation.EscalatedAt, escalation.ClaimedBy?.Value))];
    }
}
