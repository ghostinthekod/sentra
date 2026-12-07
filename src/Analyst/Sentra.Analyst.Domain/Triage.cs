namespace Sentra.Analyst.Domain;

/// <summary>Who decided a verdict: the triage agent, or the fixed rules that stand in for it.</summary>
public enum TriageDecider
{
    Agent,
    Rules,
}

/// <summary>One lookup of the triage agent: the tool it called, what it asked, and what it was told. A verdict's trail is its lookups in order.</summary>
public sealed record Lookup(string Tool, string Input, string Result);

/// <summary>
/// One triage of an incident as the Incidents module announced it: the verdict with its confidence and reasons,
/// the trail that led to it, and who decided. <see cref="DecidedBy"/> is null when the announcement did not say.
/// </summary>
public sealed record Triage
{
    public Triage(
        Verdict verdict, double confidence, IReadOnlyList<string> reasons, IReadOnlyList<Lookup> trail, TriageDecider? decidedBy, DateTimeOffset at)
    {
        if (double.IsNaN(confidence) || confidence is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(confidence), confidence, "A confidence runs from 0 to 1.");
        }

        (Verdict, Confidence, Reasons, Trail, DecidedBy, At) = (verdict, confidence, reasons, trail, decidedBy, at);
    }

    public Verdict Verdict { get; }

    public double Confidence { get; }

    public IReadOnlyList<string> Reasons { get; init; }

    public IReadOnlyList<Lookup> Trail { get; init; }

    public TriageDecider? DecidedBy { get; init; }

    public DateTimeOffset At { get; }
}
