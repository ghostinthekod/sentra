namespace Sentra.Analyst.Domain;

/// <summary>How closing an escalation ended. Being refused is an expected outcome, not an error.</summary>
public enum CloseResult
{
    Closed,
    NotClaimedByThisAnalyst,
    AlreadyClosed,
}
