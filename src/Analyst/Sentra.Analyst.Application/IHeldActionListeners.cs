using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>The people who have a tenant's approvals open right now.</summary>
public interface IHeldActionListeners
{
    /// <summary>Tells those watching the tenant what the held action looks like now.</summary>
    Task TellAsync(TenantId tenantId, ListedHeldAction action, CancellationToken ct);
}
