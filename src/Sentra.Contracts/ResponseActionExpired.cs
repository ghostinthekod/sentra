using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// No analyst decided on the held response action within the tenant's approval time limit: it will not run.
/// <paramref name="Action"/> is one of <see cref="ResponseActions"/>.
/// Published on <see cref="Topics.Responses"/>.
/// </summary>
[MessageIdentity("sentra.response-action-expired")]
public sealed record ResponseActionExpired(
    TenantId TenantId,
    Guid ActionId,
    Guid IncidentId,
    string Action,
    string EntityKind,
    string EntityId,
    DateTimeOffset ExpiredAt);
