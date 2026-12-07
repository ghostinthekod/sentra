using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>
/// Keeps the work on one message or request inside one tenant. A handler enters the tenant once, before its first query;
/// from then on the store shows that tenant's rows only (ADR 0007).
/// </summary>
public interface ITenantScope
{
    void Enter(TenantId tenantId);
}
