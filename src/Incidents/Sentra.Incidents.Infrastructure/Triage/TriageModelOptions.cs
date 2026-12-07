using System.ComponentModel.DataAnnotations;

namespace Sentra.Incidents.Infrastructure.Triage;

internal enum TriageModelProvider
{
    /// <summary>A model on Ollama, on this machine or the network. No key, no cost per call.</summary>
    Ollama,

    /// <summary>A Claude model through Anthropic's API. Needs a key; the incident leaves the machine.</summary>
    Claude,
}

/// <summary>Which model the triage agent asks (ADR 0004).</summary>
internal sealed class TriageModelOptions
{
    public const string Section = "Incidents:Triage:Model";

    [EnumDataType(typeof(TriageModelProvider))]
    public TriageModelProvider Provider { get; init; } = TriageModelProvider.Ollama;
}
