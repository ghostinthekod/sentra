using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>
/// Lets the agent judge an incident, and the rules when the agent fails, answers badly or takes too long:
/// an incident always gets a verdict (ADR 0004).
/// </summary>
public sealed partial class FallbackTriageEngine(
    ITriageEngine agent,
    ITriageEngine rules,
    IOptions<IncidentTriageOptions> options,
    TimeProvider clock,
    ILogger<FallbackTriageEngine> logger) : ITriageEngine
{
    public async Task<TriageOutcome> JudgeAsync(Incident incident, CancellationToken ct)
    {
        try
        {
            var outcome = await JudgeInTimeAsync(incident, ct);
            return outcome with { Verdict = outcome.Verdict.OrSuspiciousBelow(options.Value.ConfidenceThreshold) };
        }
        // Whatever goes wrong with the model, the incident still gets a verdict. Only the caller giving up is not the agent's failure.
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            LogFellBackToRules(failure, incident.Id.Value, incident.TenantId.Value);
            return await rules.JudgeAsync(incident, ct);
        }
    }

    private async Task<TriageOutcome> JudgeInTimeAsync(Incident incident, CancellationToken ct)
    {
        using var timeIsUp = new CancellationTokenSource(options.Value.AgentTimeout, clock);
        using var inTime = CancellationTokenSource.CreateLinkedTokenSource(ct, timeIsUp.Token);
        var outcome = await agent.JudgeAsync(incident, inTime.Token);

        // An agent stopped by the time limit may still hand over an outcome; one that arrives after the caller gave up is not taken.
        ct.ThrowIfCancellationRequested();
        return outcome;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The agent gave no usable verdict on incident {IncidentId} of tenant {TenantId}; the rules decide")]
    private partial void LogFellBackToRules(Exception failure, Guid incidentId, string tenantId);
}
