using Sentra.Response.Domain;

namespace Sentra.Response.Application;

public interface IResponseActionRepository
{
    /// <summary>Whether the tenant's incident already has a response action.</summary>
    Task<bool> ExistsForAsync(TenantId tenantId, IncidentId incidentId, CancellationToken ct);

    /// <summary>The tenant's response action, to change it. Null when the tenant has none with this id.</summary>
    Task<ResponseAction?> FindAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct);

    void Add(ResponseAction action);
}
