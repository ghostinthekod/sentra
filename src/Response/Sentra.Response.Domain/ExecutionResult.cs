namespace Sentra.Response.Domain;

/// <summary>How recording what the executor answered ended. A repeat for an action that has moved on is an expected outcome, not an error.</summary>
public enum ExecutionResult
{
    /// <summary>The action was approved and is now executed.</summary>
    Executed,

    /// <summary>The attempt failed and is counted. The action is still approved: another attempt is allowed.</summary>
    AttemptFailed,

    /// <summary>The last attempt allowed failed. The action is now failed.</summary>
    Failed,

    /// <summary>The action is not approved: never approved, or already executed or failed. Nothing changed.</summary>
    NotApproved,
}
