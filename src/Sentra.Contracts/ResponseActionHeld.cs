using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// The tenant's guardrail policy leaves the response action to an analyst: it waits for approval.
/// <paramref name="Action"/> is one of <see cref="ResponseActions"/>; <paramref name="Reason"/> says why in words.
/// <paramref name="ApprovalDeadline"/> is when the approval time limit passes and the action expires undecided;
/// null in a message from before deadlines were announced.
/// Published on <see cref="Topics.Responses"/>.
/// </summary>
[MessageIdentity("sentra.response-action-held")]
public sealed record ResponseActionHeld(
    TenantId TenantId,
    Guid ActionId,
    Guid IncidentId,
    string Action,
    string EntityKind,
    string EntityId,
    string Reason,
    DateTimeOffset DecidedAt,
    DateTimeOffset? ApprovalDeadline = null);
