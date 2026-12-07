using Microsoft.Extensions.Logging;
using Sentra.Contracts;

namespace Sentra.Analyst.Application;

/// <summary>Opens an escalation for an incident the triage handed to a human.</summary>
public sealed partial class IncidentEscalatedHandler(
    ITenantScope tenantScope,
    IEscalationRepository escalations,
    IAnalystUnitOfWork unitOfWork,
    IncidentListAnnouncer announcer,
    ILogger<IncidentEscalatedHandler> logger)
{
    public async Task Handle(IncidentEscalated escalated, CancellationToken ct)
    {
        tenantScope.Enter(escalated.ToDomainTenantId());

        // An incident is escalated once. A second announcement of the same incident is a duplicate, whatever its message id.
        if (await escalations.ExistsForAsync(escalated.ToDomainTenantId(), escalated.ToIncidentId(), ct))
        {
            return;
        }

        escalations.Add(escalated.ToEscalation());
        await unitOfWork.CommitAsync(ct);

        // The incident list shows the incident as escalated from now on.
        await announcer.AnnounceAsync(escalated.ToDomainTenantId(), escalated.ToIncidentId(), IncidentFact.IncidentEscalated, ct);
        LogOpened(escalated.IncidentId, escalated.TenantId.Value);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Escalation opened for incident {IncidentId} of tenant {TenantId}")]
    private partial void LogOpened(Guid incidentId, string tenantId);
}
