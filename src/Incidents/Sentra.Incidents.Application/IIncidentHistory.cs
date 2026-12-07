using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>The earlier incidents about an entity, for the triage agent to look up (ADR 0004).</summary>
public interface IIncidentHistory
{
    /// <summary>The entity's latest incidents that opened before the moment, newest first. Only those of the tenant.</summary>
    Task<IReadOnlyList<PastIncident>> EarlierAsync(TenantId tenantId, Entity entity, DateTimeOffset before, CancellationToken ct);
}
