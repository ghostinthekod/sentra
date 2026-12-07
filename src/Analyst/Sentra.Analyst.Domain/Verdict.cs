namespace Sentra.Analyst.Domain;

/// <summary>What triage made of an incident, as the Incidents module announced it.</summary>
public enum Verdict
{
    Benign,
    Suspicious,
    Malicious,
}
