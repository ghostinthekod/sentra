using Microsoft.Extensions.Logging;
using Sentra.Contracts;

namespace Sentra.Analyst.Application;

/// <summary>Marks a held response action as expired, so that it leaves the analysts' list and is no longer decided on.</summary>
public sealed partial class ResponseActionExpiredHandler(
    ITenantScope tenantScope,
    IHeldResponseActionRepository heldActions,
    IAnalystUnitOfWork unitOfWork,
    HeldActionAnnouncer announcer,
    ILogger<ResponseActionExpiredHandler> logger)
{
    public async Task Handle(ResponseActionExpired expired, CancellationToken ct)
    {
        var tenantId = expired.ToDomainTenantId();
        tenantScope.Enter(tenantId);

        // An action is announced as held before it is announced as expired, and messages about one entity arrive
        // in order: an expiry of an action this module does not hold is a broken invariant.
        var held = await heldActions.FindAsync(tenantId, expired.ToActionId(), ct)
            ?? throw new InvalidOperationException($"Tenant '{tenantId.Value}' has no held response action {expired.ActionId} to expire.");

        // An action expires once. A second announcement of the same expiry is a duplicate, whatever its message id.
        if (held.Expire(expired.ExpiredAt))
        {
            await unitOfWork.CommitAsync(ct);
            LogExpired(expired.ActionId, tenantId.Value);
            await announcer.AnnounceAsync(held, ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Response action {ActionId} of tenant {TenantId} expired with no decision")]
    private partial void LogExpired(Guid actionId, string tenantId);
}
