using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// The tenant's guardrail policy allows the response action: it may run.
/// <paramref name="Action"/> is one of <see cref="ResponseActions"/>; <paramref name="Reason"/> says why in words.
/// Published on <see cref="Topics.Responses"/>.
/// </summary>
[MessageIdentity("sentra.response-action-approved")]
public sealed record ResponseActionApproved(
    TenantId TenantId,
    Guid ActionId,
    Guid IncidentId,
    string Action,
    string EntityKind,
    string EntityId,
    string Reason,
    DateTimeOffset DecidedAt);
