using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

public interface IHeldResponseActionRepository
{
    /// <summary>Whether the tenant's held action is already known.</summary>
    Task<bool> ExistsAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct);

    /// <summary>The tenant's held action, to decide on it. Null when the tenant has none with this id.</summary>
    Task<HeldResponseAction?> FindAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct);

    /// <summary>Reads the held action again as it is stored now, dropping changes that could not be saved.</summary>
    Task RefreshAsync(HeldResponseAction held, CancellationToken ct);

    void Add(HeldResponseAction held);
}
