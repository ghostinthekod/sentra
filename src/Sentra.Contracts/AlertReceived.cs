using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>An alert from a tenant was accepted and stored. Published on <see cref="Topics.Alerts"/>.</summary>
[MessageIdentity("sentra.alert-received")]
public sealed record AlertReceived(
    TenantId TenantId,
    Guid AlertId,
    string SourceAlertId,
    string EntityKind,
    string EntityId,
    string Title,
    string Severity,
    DateTimeOffset OccurredAt,
    DateTimeOffset ReceivedAt);
