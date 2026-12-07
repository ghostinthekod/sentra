namespace Sentra.Analyst.Domain;

/// <summary>What an analyst decides about a response action held for approval.</summary>
public enum ApprovalDecision
{
    /// <summary>The action may run.</summary>
    Approved,

    /// <summary>The action must not run.</summary>
    Rejected,
}
