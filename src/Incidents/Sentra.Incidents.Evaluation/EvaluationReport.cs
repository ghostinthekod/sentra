using System.Globalization;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Evaluation;

/// <summary>The score of a triage engine on the labelled set: how many it got right per expected verdict, and which it missed.</summary>
internal sealed record EvaluationReport(IReadOnlyList<CaseResult> Results)
{
    public void WriteTo(TextWriter output)
    {
        foreach (var kind in Enum.GetValues<VerdictKind>())
        {
            output.WriteLine(Score($"{kind}", [.. Results.Where(result => result.Case.Expected == kind)]));
        }

        output.WriteLine(Score("All", Results));
        var misses = Results.Where(result => !result.IsRight).ToList();
        if (misses.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("Misses");
        misses.ForEach(miss => output.WriteLine($"- {miss.Case.Name}: expected {miss.Case.Expected}, got {Got(miss)}"));
    }

    private static string Score(string label, IReadOnlyList<CaseResult> results) =>
        $"{label,-11} {results.Count(result => result.IsRight)} of {results.Count} right";

    private static string Got(CaseResult miss) =>
        miss.Verdict is { } verdict
            ? string.Create(CultureInfo.InvariantCulture, $"{verdict.Kind} ({verdict.Confidence:0.00})")
            : $"no verdict ({miss.Failure})";
}
