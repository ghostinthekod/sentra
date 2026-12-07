using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// An analyst decided on a response action held for approval. <paramref name="Decision"/> is one of
/// <see cref="ApprovalDecisions"/>. The Response module applies it; a decision on an action that no longer waits changes nothing.
/// Published on <see cref="Topics.Responses"/>, keyed like every message about the action's entity.
/// </summary>
[MessageIdentity("sentra.approval-decided")]
public sealed record ApprovalDecided(
    TenantId TenantId,
    Guid ActionId,
    string Decision,
    string DecidedBy,
    DateTimeOffset DecidedAt);
