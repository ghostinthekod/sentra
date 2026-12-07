namespace Sentra.Response.Domain;

public enum GuardrailOutcome
{
    Approved,
    Blocked,
    HeldForApproval,
}

/// <summary>What a guardrail policy decided about a response action, and why.</summary>
public sealed record GuardrailDecision
{
    public GuardrailDecision(GuardrailOutcome outcome, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Outcome = outcome;
        Reason = reason;
    }

    public GuardrailOutcome Outcome { get; }

    public string Reason { get; }
}
