namespace Sentra.Incidents.Domain;

public enum VerdictKind
{
    Benign,
    Suspicious,
    Malicious,
}

/// <summary>The outcome of triage: what the incident is, how sure the triage is, and why.</summary>
public sealed record Verdict
{
    public Verdict(VerdictKind kind, double confidence, IReadOnlyList<string> reasons)
    {
        if (double.IsNaN(confidence))
        {
            throw new ArgumentOutOfRangeException(nameof(confidence), confidence, "A confidence is a number from 0 to 1.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(confidence, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(confidence, 1);
        if (reasons.Count == 0)
        {
            throw new ArgumentException("A verdict gives at least one reason.", nameof(reasons));
        }

        Kind = kind;
        Confidence = confidence;
        Reasons = [.. reasons];
    }

    public VerdictKind Kind { get; }

    public double Confidence { get; }

    public IReadOnlyList<string> Reasons { get; }

    /// <summary>The verdict of a triage that could not decide: a human looks at the incident, and no confidence is claimed.</summary>
    public static Verdict ForAnAnalyst(string reason) => new(VerdictKind.Suspicious, 0, [reason]);

    /// <summary>A verdict the triage is not sure of is not acted on as given: a human should look, so it counts as suspicious.</summary>
    public Verdict OrSuspiciousBelow(double confidenceThreshold) =>
        Confidence < confidenceThreshold ? new Verdict(VerdictKind.Suspicious, Confidence, Reasons) : this;

    // A record compares a list by reference; two verdicts with the same reasons are the same verdict.
    public bool Equals(Verdict? other) =>
        other is not null && Kind == other.Kind && Confidence.Equals(other.Confidence) && Reasons.SequenceEqual(other.Reasons);

    public override int GetHashCode() => HashCode.Combine(Kind, Confidence, Reasons.Count);
}
