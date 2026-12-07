using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// An analyst closed an escalation with what they found, one of <see cref="EscalationOutcomes"/>.
/// Published to <see cref="Topics.Incidents"/>, keyed like every message about the incident's entity.
/// </summary>
[MessageIdentity("sentra.escalation-closed")]
public sealed record EscalationClosed(
    TenantId TenantId,
    Guid EscalationId,
    Guid IncidentId,
    string EntityKind,
    string EntityId,
    string Outcome,
    string ClosedBy,
    DateTimeOffset ClosedAt);
