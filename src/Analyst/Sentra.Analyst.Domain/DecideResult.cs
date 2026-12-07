namespace Sentra.Analyst.Domain;

/// <summary>How deciding on a held response action ended. Being refused is an expected outcome, not an error.</summary>
public enum DecideResult
{
    Decided,
    AlreadyDecided,

    /// <summary>The approval time limit passed before an analyst decided.</summary>
    Expired,
}
