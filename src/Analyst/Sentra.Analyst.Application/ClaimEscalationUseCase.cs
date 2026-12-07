using Microsoft.Extensions.Logging;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>How a claim ended, and who has the escalation now.</summary>
public sealed record ClaimAnswer(ClaimResult Result, AnalystId? ClaimedBy);

/// <summary>An analyst takes an escalation on.</summary>
public sealed partial class ClaimEscalationUseCase(
    ITenantScope tenantScope,
    IEscalationRepository escalations,
    IAnalystUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<ClaimEscalationUseCase> logger)
{
    /// <summary>Null when the tenant has no such escalation.</summary>
    public async Task<ClaimAnswer?> ExecuteAsync(TenantId tenantId, EscalationId id, AnalystId analyst, CancellationToken ct)
    {
        tenantScope.Enter(tenantId);
        var escalation = await escalations.FindAsync(tenantId, id, ct);
        if (escalation is null)
        {
            return null;
        }

        var result = escalation.Claim(analyst, clock.GetUtcNow());
        if (result == ClaimResult.Claimed && !await unitOfWork.TryCommitAsync([], ct))
        {
            // Someone changed the escalation between the read and the save. The escalation as it is now
            // gives the answer: it may be this analyst's own second request that got there first.
            // An escalation never goes back to unclaimed, so this second answer changes nothing that needs saving.
            await escalations.RefreshAsync(escalation, ct);
            result = escalation.Claim(analyst, clock.GetUtcNow());
        }

        LogClaim(id.Value, tenantId.Value, analyst.Value, result);
        return new ClaimAnswer(result, escalation.ClaimedBy);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Claim on escalation {EscalationId} of tenant {TenantId} by {Analyst}: {Result}")]
    private partial void LogClaim(Guid escalationId, string tenantId, string analyst, ClaimResult result);
}
