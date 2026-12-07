namespace Sentra.Analyst.Domain;

/// <summary>What the analyst found when closing an escalation.</summary>
public enum EscalationOutcome
{
    /// <summary>The incident was a real threat.</summary>
    TruePositive,

    /// <summary>The incident was harmless.</summary>
    FalsePositive,
}
