using Microsoft.EntityFrameworkCore;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Infrastructure.Persistence;

internal sealed class ActionsAwaitingApproval(AnalystDbContext db) : IActionsAwaitingApproval
{
    public async Task<IReadOnlyList<ListedHeldAction>> OfTenantAsync(TenantId tenantId, CancellationToken ct)
    {
        var awaiting = await db.HeldActions.AsNoTracking()
            .Where(held => held.TenantId == tenantId && held.Decision == null && held.ExpiredAt == null)
            .OrderBy(held => held.HeldAt).ThenBy(held => held.Id)
            .ToListAsync(ct);
        return [.. awaiting.Select(ListedHeldAction.Of)];
    }
}
