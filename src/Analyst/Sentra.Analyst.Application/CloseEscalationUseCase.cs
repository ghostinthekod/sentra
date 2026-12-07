using Microsoft.Extensions.Logging;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>The analyst who has an escalation closes it with what they found.</summary>
public sealed partial class CloseEscalationUseCase(
    ITenantScope tenantScope,
    IEscalationRepository escalations,
    IAnalystUnitOfWork unitOfWork,
    IncidentListAnnouncer announcer,
    TimeProvider clock,
    ILogger<CloseEscalationUseCase> logger)
{
    /// <summary>Null when the tenant has no such escalation.</summary>
    public async Task<CloseResult?> ExecuteAsync(
        TenantId tenantId, EscalationId id, AnalystId analyst, EscalationOutcome outcome, CancellationToken ct)
    {
        tenantScope.Enter(tenantId);
        var escalation = await escalations.FindAsync(tenantId, id, ct);
        if (escalation is null)
        {
            return null;
        }

        var result = escalation.Close(analyst, outcome, clock.GetUtcNow());
        if (result == CloseResult.Closed && !await unitOfWork.TryCommitAsync([.. escalation.ToMessagesForOtherModules()], ct))
        {
            // Someone changed the escalation between the read and the save, and nothing of this close was stored
            // or published. The escalation as it is now gives the answer. Only a close changes a claimed
            // escalation, so this second answer changes nothing that needs saving.
            await escalations.RefreshAsync(escalation, ct);
            result = escalation.Close(analyst, outcome, clock.GetUtcNow());
        }

        if (result == CloseResult.Closed)
        {
            // The incident list shows the incident as closed, with the outcome, from now on.
            await announcer.AnnounceAsync(tenantId, escalation.IncidentId, IncidentFact.EscalationClosed, ct);
        }

        LogClose(id.Value, tenantId.Value, outcome, result);
        return result;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Close of escalation {EscalationId} of tenant {TenantId} as {Outcome}: {Result}")]
    private partial void LogClose(Guid escalationId, string tenantId, EscalationOutcome outcome, CloseResult result);
}
