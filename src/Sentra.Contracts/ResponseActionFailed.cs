using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// The executor could not carry out the approved response action in the attempts allowed: it did not run,
/// and <paramref name="Reason"/> is what the executor said last.
/// <paramref name="Action"/> is one of <see cref="ResponseActions"/>.
/// Published on <see cref="Topics.Responses"/>.
/// </summary>
[MessageIdentity("sentra.response-action-failed")]
public sealed record ResponseActionFailed(
    TenantId TenantId,
    Guid ActionId,
    Guid IncidentId,
    string Action,
    string EntityKind,
    string EntityId,
    string Reason,
    DateTimeOffset FailedAt);
