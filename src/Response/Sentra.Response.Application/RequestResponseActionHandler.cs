using Microsoft.Extensions.Logging;
using Sentra.Contracts;
using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>Creates the response action a malicious incident asked for, decided by the tenant's guardrail policy.</summary>
public sealed partial class RequestResponseActionHandler(
    ITenantScope tenantScope,
    IResponseActionRepository actions,
    IGuardrailPolicyRepository policies,
    ResponseActionTransitions transitions,
    TimeProvider clock,
    ILogger<RequestResponseActionHandler> logger)
{
    public async Task Handle(RequestResponseAction command, CancellationToken ct)
    {
        var tenantId = command.ToDomainTenantId();
        tenantScope.Enter(tenantId);

        // An incident is answered once. A second request for the same incident is a duplicate, whatever its message id.
        if (await actions.ExistsForAsync(tenantId, command.ToIncidentId(), ct))
        {
            return;
        }

        var policy = await policies.FindAsync(tenantId, ct) ?? GuardrailPolicy.HoldEverything(tenantId);
        var action = ResponseAction.Request(ResponseActionId.New(), command.ToIncidentId(), command.ToTarget(), policy, clock.GetUtcNow());
        actions.Add(action);
        await transitions.CommitAsync(action, ct);
        LogDecided(action.Id.Value, command.IncidentId, tenantId.Value, action.Kind, action.Decision.Outcome);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Response action {ActionId} for incident {IncidentId} of tenant {TenantId}: {Kind} is {Outcome}")]
    private partial void LogDecided(Guid actionId, Guid incidentId, string tenantId, ResponseActionKind kind, GuardrailOutcome outcome);
}
