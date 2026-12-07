using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Evaluation;

/// <summary>What the triage made of one labelled incident: a verdict, or why it gave none.</summary>
internal sealed record CaseResult(EvaluationCase Case, Verdict? Verdict, string? Failure)
{
    public bool IsRight => Verdict?.Kind == Case.Expected;
}

/// <summary>Lets a triage engine judge each labelled incident and keeps what it said.</summary>
internal sealed class TriageEvaluator(ITriageEngine engine)
{
    public async Task<EvaluationReport> EvaluateAsync(IReadOnlyList<EvaluationCase> cases, CancellationToken ct)
    {
        var results = new List<CaseResult>();
        foreach (var labelled in cases)
        {
            results.Add(await JudgeAsync(labelled, ct));
        }

        return new EvaluationReport(results);
    }

    private async Task<CaseResult> JudgeAsync(EvaluationCase labelled, CancellationToken ct)
    {
        try
        {
            var outcome = await engine.JudgeAsync(labelled.ToIncident(), ct);
            return new CaseResult(labelled, outcome.Verdict, null);
        }
        // An engine that fails on one incident has missed it; the rest of the set is still worth scoring.
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            return new CaseResult(labelled, null, failure.Message);
        }
    }
}
