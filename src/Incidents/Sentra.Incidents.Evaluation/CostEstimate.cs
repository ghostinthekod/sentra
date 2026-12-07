namespace Sentra.Incidents.Evaluation;

/// <summary>What a run against a paid model may cost, in US dollars: usually, and when every incident uses all its lookups. Neither is a ceiling: both assume a size per request.</summary>
internal sealed record CostEstimate(decimal Typical, decimal WithEveryLookup)
{
    // After its last allowed lookup the agent may be refused one more, and is then asked once for its verdict.
    private const int RequestsBeyondTheLookups = 2;

    public static CostEstimate For(int incidents, int maxLookups, EvaluationOptions prices)
    {
        var perRequest =
            ((prices.InputTokensPerRequest * prices.InputPricePerMillionTokens)
                + (prices.OutputTokensPerRequest * prices.OutputPricePerMillionTokens)) / 1_000_000m;
        return new CostEstimate(
            incidents * prices.TypicalRequestsPerIncident * perRequest,
            incidents * (maxLookups + RequestsBeyondTheLookups) * perRequest);
    }
}
