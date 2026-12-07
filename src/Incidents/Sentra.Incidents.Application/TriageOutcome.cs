using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>
/// What a triage engine hands back: the verdict, the trail that led to it (empty for the rules),
/// and who decided.
/// </summary>
public sealed record TriageOutcome(Verdict Verdict, IReadOnlyList<Lookup> Trail, TriageDecider DecidedBy);
