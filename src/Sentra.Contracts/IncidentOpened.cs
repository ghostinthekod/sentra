using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>The first alert about an entity opened an incident. Published on <see cref="Topics.Incidents"/>.</summary>
[MessageIdentity("sentra.incident-opened")]
public sealed record IncidentOpened(
    TenantId TenantId,
    Guid IncidentId,
    string EntityKind,
    string EntityId,
    Guid FirstAlertId,
    DateTimeOffset OpenedAt,
    DateTimeOffset WindowEndsAt);
