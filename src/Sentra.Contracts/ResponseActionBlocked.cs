using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// The tenant's guardrail policy forbids the response action. An expected outcome, and the end of the action.
/// <paramref name="Action"/> is one of <see cref="ResponseActions"/>; <paramref name="Reason"/> says why in words.
/// Published on <see cref="Topics.Responses"/>.
/// </summary>
[MessageIdentity("sentra.response-action-blocked")]
public sealed record ResponseActionBlocked(
    TenantId TenantId,
    Guid ActionId,
    Guid IncidentId,
    string Action,
    string EntityKind,
    string EntityId,
    string Reason,
    DateTimeOffset DecidedAt);
