using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>
/// Where a browser with the approvals open listens for changes. A connection watches one tenant at a time
/// and is told each fact that changed one of its held actions, named after the fact, with the action as listed from now on.
/// </summary>
internal sealed class ApprovalsHub(IAuthorizationService authorization) : TenantHub(authorization)
{
    public const string Path = "/hubs/approvals";

    /// <summary>
    /// The name of the message a browser receives: the fact that brought the action where it stands, by its name between modules.
    /// A held action only moves on, and each status is reached by one fact.
    /// </summary>
    public static string MessageFor(HeldActionStatus status) => status switch
    {
        HeldActionStatus.AwaitingApproval => "ResponseActionHeld",
        HeldActionStatus.Approved or HeldActionStatus.Rejected => "ApprovalDecided",
        HeldActionStatus.Expired => "ResponseActionExpired",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "A status no fact leads to."),
    };
}

/// <summary>Tells the browsers that watch a tenant's approvals through the hub.</summary>
internal sealed class SignalRHeldActionListeners(IHubContext<ApprovalsHub> hub) : IHeldActionListeners
{
    public Task TellAsync(TenantId tenantId, ListedHeldAction action, CancellationToken ct) =>
        hub.Clients.Group(tenantId.Value).SendAsync(ApprovalsHub.MessageFor(action.Status), HeldActionResponse.Of(action), ct);
}
