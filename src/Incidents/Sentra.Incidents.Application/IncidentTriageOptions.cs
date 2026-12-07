using System.ComponentModel.DataAnnotations;

namespace Sentra.Incidents.Application;

public enum TriageEngineKind
{
    /// <summary>Fixed rules on the severities of the alerts.</summary>
    Rules,

    /// <summary>The LLM agent, with the rules as fallback (ADR 0004).</summary>
    Agent,
}

public sealed class IncidentTriageOptions
{
    public const string Section = "Incidents:Triage";

    /// <summary>How long an incident must go without a new alert before it is triaged.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:10:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan SettleDelay { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Who judges an incident.</summary>
    [EnumDataType(typeof(TriageEngineKind))]
    public TriageEngineKind Engine { get; init; } = TriageEngineKind.Rules;

    /// <summary>How long the agent may take over one incident before the rules decide instead.</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", MaxAgentTimeout, ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan AgentTimeout { get; init; } = TimeSpan.FromSeconds(90);

    /// <summary>The confidence below which the agent's verdict is treated as suspicious.</summary>
    [Range(0.0, 1.0)]
    public double ConfidenceThreshold { get; init; } = 0.7;

    /// <summary>How many lookups the agent may make for one incident. Further ones are refused.</summary>
    [Range(0, 20)]
    public int MaxLookups { get; init; } = 5;

    /// <summary>The longest an agent timeout may be. Handling a message must be allowed longer than this.</summary>
    public const string MaxAgentTimeout = "00:04:00";
}
