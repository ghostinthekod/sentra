namespace Sentra.Incidents.Domain;

/// <summary>Who decided a verdict: the triage agent, or the fixed rules that stand in when the agent gives no usable verdict.</summary>
public enum TriageDecider
{
    Agent,
    Rules,
}
