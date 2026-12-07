namespace Sentra.Contracts;

/// <summary>The outcomes an <see cref="EscalationClosed"/> can carry.</summary>
public static class EscalationOutcomes
{
    /// <summary>The incident was a real threat.</summary>
    public const string TruePositive = "true-positive";

    /// <summary>The incident was harmless.</summary>
    public const string FalsePositive = "false-positive";
}
