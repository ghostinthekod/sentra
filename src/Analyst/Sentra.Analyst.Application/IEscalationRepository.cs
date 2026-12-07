using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

public interface IEscalationRepository
{
    /// <summary>Whether the tenant's incident already has an escalation.</summary>
    Task<bool> ExistsForAsync(TenantId tenantId, IncidentId incidentId, CancellationToken ct);

    /// <summary>The tenant's escalation, to change it. Null when the tenant has none with this id.</summary>
    Task<Escalation?> FindAsync(TenantId tenantId, EscalationId id, CancellationToken ct);

    /// <summary>Reads the escalation again as it is stored now, dropping changes that could not be saved.</summary>
    Task RefreshAsync(Escalation escalation, CancellationToken ct);

    void Add(Escalation escalation);
}
