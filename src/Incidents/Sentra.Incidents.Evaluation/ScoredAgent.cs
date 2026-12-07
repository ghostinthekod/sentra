using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Evaluation;

/// <summary>
/// The agent as the Pipeline Worker treats it, minus the fallback to the rules: it gets the same time,
/// and a verdict below the confidence threshold counts as suspicious. With no fallback, an agent that fails
/// or runs out of time shows as a miss.
/// </summary>
internal sealed class ScoredAgent(ITriageEngine agent, IncidentTriageOptions options, TimeProvider clock) : ITriageEngine
{
    public async Task<TriageOutcome> JudgeAsync(Incident incident, CancellationToken ct)
    {
        using var timeIsUp = new CancellationTokenSource(options.AgentTimeout, clock);
        using var inTime = CancellationTokenSource.CreateLinkedTokenSource(ct, timeIsUp.Token);
        try
        {
            var outcome = await agent.JudgeAsync(incident, inTime.Token);
            return outcome with { Verdict = outcome.Verdict.OrSuspiciousBelow(options.ConfidenceThreshold) };
        }
        catch (OperationCanceledException) when (timeIsUp.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException($"The agent took longer than {options.AgentTimeout}");
        }
    }
}
