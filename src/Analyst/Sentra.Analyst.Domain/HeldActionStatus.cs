namespace Sentra.Analyst.Domain;

/// <summary>Where a held response action stands, as far as an analyst is concerned.</summary>
public enum HeldActionStatus
{
    AwaitingApproval,
    Approved,
    Rejected,
    Expired,
}
