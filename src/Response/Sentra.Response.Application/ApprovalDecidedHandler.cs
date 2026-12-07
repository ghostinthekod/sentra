using Microsoft.Extensions.Logging;
using Sentra.Contracts;
using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>Applies an analyst's decision to the response action that was held for it (ADR 0015).</summary>
public sealed partial class ApprovalDecidedHandler(
    ITenantScope tenantScope,
    IResponseActionRepository actions,
    ResponseActionTransitions transitions,
    ILogger<ApprovalDecidedHandler> logger)
{
    public async Task Handle(ApprovalDecided decided, CancellationToken ct)
    {
        var tenantId = decided.ToDomainTenantId();
        tenantScope.Enter(tenantId);

        // An action is stored before it is announced as held, so a decision on one this tenant does not have is a broken invariant.
        var action = await actions.FindAsync(tenantId, decided.ToActionId(), ct)
            ?? throw new InvalidOperationException($"Tenant '{tenantId.Value}' has no response action {decided.ActionId} to decide on.");

        var result = decided.ApplyTo(action);
        if (result == ApprovalResult.Decided)
        {
            await transitions.CommitAsync(action, ct);
        }

        // The first decision stands. A later one, or the same one delivered again, changes nothing and is no failure.
        LogDecided(decided.ActionId, tenantId.Value, decided.Decision, decided.DecidedBy, result);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Decision '{Decision}' by {Analyst} on response action {ActionId} of tenant {TenantId}: {Result}")]
    private partial void LogDecided(Guid actionId, string tenantId, string decision, string analyst, ApprovalResult result);
}
