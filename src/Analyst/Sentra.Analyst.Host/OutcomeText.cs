using Sentra.Analyst.Domain;
using Sentra.Contracts;

namespace Sentra.Analyst.Host;

/// <summary>The outcome of an escalation as the API's callers write it: the same words the message carries.</summary>
internal static class OutcomeText
{
    public const string TruePositive = EscalationOutcomes.TruePositive;
    public const string FalsePositive = EscalationOutcomes.FalsePositive;

    public static string? Of(EscalationOutcome? outcome) => outcome switch
    {
        null => null,
        EscalationOutcome.TruePositive => TruePositive,
        EscalationOutcome.FalsePositive => FalsePositive,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "An outcome without a word in the API."),
    };

    public static EscalationOutcome? Parse(string? text) => text switch
    {
        TruePositive => EscalationOutcome.TruePositive,
        FalsePositive => EscalationOutcome.FalsePositive,
        _ => null,
    };
}
