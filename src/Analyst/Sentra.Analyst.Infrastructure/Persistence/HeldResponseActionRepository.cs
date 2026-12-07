using Microsoft.EntityFrameworkCore;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Infrastructure.Persistence;

internal sealed class HeldResponseActionRepository(AnalystDbContext db) : IHeldResponseActionRepository
{
    public Task<bool> ExistsAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct) =>
        db.HeldActions.AsNoTracking().AnyAsync(held => held.TenantId == tenantId && held.Id == id, ct);

    public Task<HeldResponseAction?> FindAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct) =>
        db.HeldActions.SingleOrDefaultAsync(held => held.TenantId == tenantId && held.Id == id, ct);

    public Task RefreshAsync(HeldResponseAction held, CancellationToken ct) => db.Entry(held).ReloadAsync(ct);

    public void Add(HeldResponseAction held) => db.HeldActions.Add(held);
}
