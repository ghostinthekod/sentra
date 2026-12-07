using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// An alert joined an incident: the alert that opened it, or a later one about the same entity.
/// Published on <see cref="Topics.Incidents"/>, once per alert of an incident (ADR 0020).
/// </summary>
[MessageIdentity("sentra.alert-joined-incident")]
public sealed record AlertJoinedIncident(
    TenantId TenantId,
    Guid IncidentId,
    string EntityKind,
    string EntityId,
    Guid AlertId,
    string Title,
    string Severity,
    DateTimeOffset OccurredAt);
