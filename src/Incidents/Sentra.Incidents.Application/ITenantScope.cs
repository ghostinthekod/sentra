using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>
/// Keeps the work on one message inside one tenant. A handler enters the tenant once, before its first query;
/// from then on the store shows that tenant's rows only (ADR 0007).
/// </summary>
public interface ITenantScope
{
    void Enter(TenantId tenantId);
}
