using Sentra.Response.Domain;

namespace Sentra.Response.Application;

public interface IGuardrailPolicyRepository
{
    /// <summary>The policy the tenant has set, to read. Null when the tenant has set none.</summary>
    Task<GuardrailPolicy?> FindAsync(TenantId tenantId, CancellationToken ct);
}
