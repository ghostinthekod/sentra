namespace Sentra.Contracts;

/// <summary>The decisions an <see cref="ApprovalDecided"/> can carry.</summary>
public static class ApprovalDecisions
{
    /// <summary>The action may run.</summary>
    public const string Approved = "approved";

    /// <summary>The action must not run.</summary>
    public const string Rejected = "rejected";
}
