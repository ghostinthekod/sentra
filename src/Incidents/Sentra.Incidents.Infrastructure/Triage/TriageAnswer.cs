using System.ComponentModel;
using System.Text.Json.Serialization;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Triage;

/// <summary>The shape the model must answer in. Its JSON schema is sent with every request.</summary>
internal sealed record TriageAnswer
{
    [JsonRequired]
    [JsonConverter(typeof(VerdictKindByName))]
    [Description("What the incident is.")]
    public VerdictKind Verdict { get; init; }

    [JsonRequired]
    [Description("How sure you are of the verdict, from 0 (a guess) to 1 (certain).")]
    public double Confidence { get; init; }

    [JsonRequired]
    [Description("The facts from the alerts that led to the verdict, one short sentence each. At least one.")]
    public IReadOnlyList<string> Reasons { get; init; } = [];

    /// <summary>Throws when the answer breaks the rules of a verdict: the caller treats that as no answer.</summary>
    public Verdict ToVerdict() => new(Verdict, Confidence, Reasons);

    // A verdict is one of the three names. A number would pick a verdict by position, or one that does not exist.
    private sealed class VerdictKindByName() : JsonStringEnumConverter<VerdictKind>(allowIntegerValues: false);
}
