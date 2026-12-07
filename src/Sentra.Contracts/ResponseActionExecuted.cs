using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// The executor carried out the approved response action in the tenant's environment.
/// <paramref name="Action"/> is one of <see cref="ResponseActions"/>.
/// Published on <see cref="Topics.Responses"/>.
/// </summary>
[MessageIdentity("sentra.response-action-executed")]
public sealed record ResponseActionExecuted(
    TenantId TenantId,
    Guid ActionId,
    Guid IncidentId,
    string Action,
    string EntityKind,
    string EntityId,
    DateTimeOffset ExecutedAt);
