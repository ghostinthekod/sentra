namespace Sentra.Analyst.Domain;

public enum EscalationStatus
{
    /// <summary>Waits for an outcome, whether or not an analyst has claimed it.</summary>
    Open,
    Closed,
}
