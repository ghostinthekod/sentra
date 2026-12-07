using System.Globalization;
using Microsoft.Extensions.AI;

namespace Sentra.Incidents.Evaluation;

/// <summary>What the developer reads before anything is sent to a model: where the incidents go and what that may cost.</summary>
internal static class CostNotice
{
    public static string For(ChatClientMetadata? model, int incidents, int maxLookups, EvaluationOptions prices)
    {
        var sends = $"This sends {incidents} incidents to the model {NameOf(model)}.";

        // Prices are per model: another model, also of the same provider, is not priced with them.
        return model?.DefaultModelId == prices.PricedModel
            ? $"{sends}\n{Priced(CostEstimate.For(incidents, maxLookups, prices))}"
            : $"{sends}\nNo price per token is known for this model, so no cost is estimated.";
    }

    private static string NameOf(ChatClientMetadata? model) =>
        model is null ? "of the settings" : $"{model.DefaultModelId} ({model.ProviderName})";

    private static string Priced(CostEstimate estimate) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""
            Estimated cost: about ${estimate.Typical:0.0000}, or ${estimate.WithEveryLookup:0.0000} if every incident uses all its lookups.
            This is an estimate from assumed token counts and the prices in triage-evaluation.json, not a ceiling: long answers cost more.
            """);
}
