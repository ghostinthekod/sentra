namespace Sentra.Analyst.Domain;

/// <summary>How a claim on an escalation ended. Being refused is an expected outcome, not an error.</summary>
public enum ClaimResult
{
    Claimed,
    ClaimedByAnother,
    Closed,
}
