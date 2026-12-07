using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Persistence;

/// <summary>Holds the tenant of one message: it lives as long as the scope the message is handled in.</summary>
internal sealed class TenantScope : ITenantScope
{
    private TenantId? _tenantId;

    /// <summary>The tenant every query is kept inside. A query before a tenant is entered is a programming error.</summary>
    public TenantId TenantId =>
        _tenantId ?? throw new InvalidOperationException("No tenant was entered: enter the tenant before the first query.");

    public void Enter(TenantId tenantId)
    {
        if (_tenantId is { } current && current != tenantId)
        {
            throw new InvalidOperationException($"The work is inside tenant '{current.Value}' and does not move to another.");
        }

        _tenantId = tenantId;
    }
}
