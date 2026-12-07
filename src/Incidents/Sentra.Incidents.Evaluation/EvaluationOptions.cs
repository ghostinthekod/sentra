using System.ComponentModel.DataAnnotations;

namespace Sentra.Incidents.Evaluation;

/// <summary>What a run against a paid model is assumed to cost. Prices are in US dollars and change: check them before trusting the estimate.</summary>
internal sealed class EvaluationOptions
{
    public const string Section = "Evaluation";

    /// <summary>The model the prices are for. No cost is estimated for any other.</summary>
    [Required]
    public string PricedModel { get; init; } = string.Empty;

    [Range(typeof(decimal), "0.000001", "1000", ParseLimitsInInvariantCulture = true)]
    public decimal InputPricePerMillionTokens { get; init; }

    [Range(typeof(decimal), "0.000001", "1000", ParseLimitsInInvariantCulture = true)]
    public decimal OutputPricePerMillionTokens { get; init; }

    /// <summary>Assumed size of one request: the instructions, the incident, the tools and the lookups so far.</summary>
    [Range(1, 1_000_000)]
    public int InputTokensPerRequest { get; init; } = 1500;

    [Range(1, 1_000_000)]
    public int OutputTokensPerRequest { get; init; } = 400;

    /// <summary>A lookup and the verdict: what an incident usually takes.</summary>
    [Range(1, 100)]
    public int TypicalRequestsPerIncident { get; init; } = 2;
}
