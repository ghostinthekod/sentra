using Microsoft.Extensions.Logging;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>How a decision ended, with the decision the held action has now and who made it: both null for one that expired undecided.</summary>
public sealed record DecideAnswer(DecideResult Result, ApprovalDecision? Decision, AnalystId? DecidedBy);

/// <summary>An analyst approves or rejects a response action held for approval.</summary>
public sealed partial class DecideApprovalUseCase(
    ITenantScope tenantScope,
    IHeldResponseActionRepository heldActions,
    IAnalystUnitOfWork unitOfWork,
    HeldActionAnnouncer announcer,
    TimeProvider clock,
    ILogger<DecideApprovalUseCase> logger)
{
    /// <summary>Null when the tenant has no such held action.</summary>
    public async Task<DecideAnswer?> ExecuteAsync(
        TenantId tenantId, ResponseActionId id, AnalystId analyst, ApprovalDecision decision, CancellationToken ct)
    {
        tenantScope.Enter(tenantId);
        var held = await heldActions.FindAsync(tenantId, id, ct);
        if (held is null)
        {
            return null;
        }

        var result = held.Decide(decision, analyst, clock.GetUtcNow());
        if (result == DecideResult.Decided && !await unitOfWork.TryCommitAsync([.. held.ToMessagesForOtherModules()], ct))
        {
            // Someone decided, or the action expired, between the read and the save, and nothing of this decision was stored or published.
            // The held action as it is now gives the answer. A decision or an expiry is never taken back, so this second answer
            // changes nothing that needs saving.
            await heldActions.RefreshAsync(held, ct);
            result = held.Decide(decision, analyst, clock.GetUtcNow());
        }

        LogDecision(id.Value, tenantId.Value, decision, analyst.Value, result);
        if (result == DecideResult.Decided)
        {
            await announcer.AnnounceAsync(held, ct);
        }

        return new DecideAnswer(result, held.Decision, held.DecidedBy);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Decision {Decision} on response action {ActionId} of tenant {TenantId} by {Analyst}: {Result}")]
    private partial void LogDecision(Guid actionId, string tenantId, ApprovalDecision decision, string analyst, DecideResult result);
}
