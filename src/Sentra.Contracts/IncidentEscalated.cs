using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// A suspicious verdict handed an incident to a human analyst. Announced once per incident, with the confidence
/// and reasons of the verdict that escalated it. Published on <see cref="Topics.Incidents"/>.
/// </summary>
[MessageIdentity("sentra.incident-escalated")]
public sealed record IncidentEscalated(
    TenantId TenantId,
    Guid IncidentId,
    string EntityKind,
    string EntityId,
    double Confidence,
    IReadOnlyList<string> Reasons,
    DateTimeOffset EscalatedAt);
