using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// An incident was triaged. <paramref name="Verdict"/> is benign, suspicious or malicious;
/// <paramref name="Confidence"/> runs from 0 to 1. <paramref name="Trail"/> is what the triage agent looked up, in order.
/// <paramref name="DecidedBy"/> is agent or rules. Both are missing on a message written before ADR 0020.
/// Published on <see cref="Topics.Incidents"/>.
/// </summary>
[MessageIdentity("sentra.incident-triaged")]
public sealed record IncidentTriaged(
    TenantId TenantId,
    Guid IncidentId,
    string EntityKind,
    string EntityId,
    string Verdict,
    double Confidence,
    IReadOnlyList<string> Reasons,
    DateTimeOffset TriagedAt,
    IReadOnlyList<Lookup>? Trail = null,
    string? DecidedBy = null);
