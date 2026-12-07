namespace Sentra.Response.Domain;

/// <summary>How an analyst's decision on a held response action, or its timeout, ended. Coming too late is an expected outcome, not an error.</summary>
public enum ApprovalResult
{
    /// <summary>The action awaited approval and now has the analyst's decision.</summary>
    Decided,

    /// <summary>The action awaited approval past its time limit and is now expired.</summary>
    Expired,

    /// <summary>The action was decided before, by the policy or by an earlier decision, or it expired. Nothing changed.</summary>
    NotAwaitingApproval,
}
