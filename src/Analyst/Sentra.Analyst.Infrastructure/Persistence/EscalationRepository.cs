using Microsoft.EntityFrameworkCore;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Infrastructure.Persistence;

internal sealed class EscalationRepository(AnalystDbContext db) : IEscalationRepository
{
    public Task<bool> ExistsForAsync(TenantId tenantId, IncidentId incidentId, CancellationToken ct) =>
        db.Escalations.AsNoTracking().AnyAsync(escalation => escalation.TenantId == tenantId && escalation.IncidentId == incidentId, ct);

    public Task<Escalation?> FindAsync(TenantId tenantId, EscalationId id, CancellationToken ct) =>
        db.Escalations.SingleOrDefaultAsync(escalation => escalation.TenantId == tenantId && escalation.Id == id, ct);

    public Task RefreshAsync(Escalation escalation, CancellationToken ct) => db.Entry(escalation).ReloadAsync(ct);

    public void Add(Escalation escalation) => db.Escalations.Add(escalation);
}
