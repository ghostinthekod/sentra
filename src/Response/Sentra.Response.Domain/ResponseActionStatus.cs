namespace Sentra.Response.Domain;

public enum ResponseActionStatus
{
    Approved,
    Blocked,

    /// <summary>Held by the guardrail policy until an analyst decides.</summary>
    AwaitingApproval,

    /// <summary>Held, and no analyst decided within the tenant's approval time limit. The end of the action.</summary>
    Expired,

    /// <summary>Approved, and carried out by the executor. The end of the action.</summary>
    Executed,

    /// <summary>Approved, and the executor could not carry it out in the attempts allowed. The end of the action.</summary>
    Failed,
}
