using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>An earlier incident about an entity, as the triage agent reads it: when it opened, how it ended, and what its alerts said.</summary>
public sealed record PastIncident(DateTimeOffset OpenedAt, IncidentStatus Status, VerdictKind? Verdict, IReadOnlyList<string> AlertTitles);
