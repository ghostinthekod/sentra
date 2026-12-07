using Microsoft.Extensions.Logging;
using Sentra.Contracts;

namespace Sentra.Analyst.Application;

/// <summary>Keeps a response action the guardrail policy held, so that an analyst can decide on it.</summary>
public sealed partial class ResponseActionHeldHandler(
    ITenantScope tenantScope,
    IHeldResponseActionRepository heldActions,
    IAnalystUnitOfWork unitOfWork,
    HeldActionAnnouncer announcer,
    ILogger<ResponseActionHeldHandler> logger)
{
    public async Task Handle(ResponseActionHeld held, CancellationToken ct)
    {
        tenantScope.Enter(held.ToDomainTenantId());

        // An action is held once. A second announcement of the same action is a duplicate, whatever its message id.
        if (await heldActions.ExistsAsync(held.ToDomainTenantId(), held.ToActionId(), ct))
        {
            return;
        }

        var action = held.ToHeldResponseAction();
        heldActions.Add(action);
        await unitOfWork.CommitAsync(ct);
        LogHeld(held.ActionId, held.TenantId.Value);
        await announcer.AnnounceAsync(action, ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Response action {ActionId} of tenant {TenantId} awaits an analyst's approval")]
    private partial void LogHeld(Guid actionId, string tenantId);
}
