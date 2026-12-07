using Microsoft.EntityFrameworkCore;
using Sentra.Response.Application;
using Sentra.Response.Domain;

namespace Sentra.Response.Infrastructure.Persistence;

internal sealed class GuardrailPolicyRepository(ResponseDbContext db) : IGuardrailPolicyRepository
{
    public Task<GuardrailPolicy?> FindAsync(TenantId tenantId, CancellationToken ct) =>
        db.Policies.AsNoTracking().SingleOrDefaultAsync(policy => policy.TenantId == tenantId, ct);
}
