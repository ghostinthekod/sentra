using Microsoft.Extensions.Logging;
using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>Expires a held response action whose approval time limit has passed with no decision (ADR 0015).</summary>
public sealed partial class ExpireResponseActionHandler(
    ITenantScope tenantScope,
    IResponseActionRepository actions,
    ResponseActionTransitions transitions,
    TimeProvider clock,
    ILogger<ExpireResponseActionHandler> logger)
{
    public async Task Handle(ExpireResponseAction command, CancellationToken ct)
    {
        var tenantId = new TenantId(command.TenantId);
        tenantScope.Enter(tenantId);

        // The command is stored in the transaction that stores the action, so an action it cannot find is a broken invariant.
        var action = await actions.FindAsync(tenantId, new ResponseActionId(command.ActionId), ct)
            ?? throw new InvalidOperationException($"Tenant '{tenantId.Value}' has no response action {command.ActionId} to expire.");

        var result = action.Expire(clock.GetUtcNow());
        if (result == ApprovalResult.Expired)
        {
            await transitions.CommitAsync(action, ct);
        }

        // An analyst who decided in time has settled the action: the timeout then changes nothing and is no failure.
        LogExpiry(command.ActionId, tenantId.Value, result);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Approval timeout of response action {ActionId} of tenant {TenantId}: {Result}")]
    private partial void LogExpiry(Guid actionId, string tenantId, ApprovalResult result);
}
