using System.Diagnostics.Metrics;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Triage;

/// <summary>
/// Measures how long the engine took to reach a verdict, for the pipeline dashboard. Wraps whichever engine was chosen,
/// so the measure covers the agent, its fallback to the rules, and the rules alone alike.
/// </summary>
public sealed class MeasuredTriageEngine(ITriageEngine measured, IMeterFactory meters, TimeProvider clock) : ITriageEngine
{
    public const string MeterName = "Sentra.Incidents";

    private readonly Histogram<double> _duration = meters.Create(MeterName).CreateHistogram<double>(
        "sentra.triage.duration", unit: "s", description: "How long triage took to reach a verdict on an incident.");

    public async Task<TriageOutcome> JudgeAsync(Incident incident, CancellationToken ct)
    {
        var started = clock.GetTimestamp();
        var outcome = await measured.JudgeAsync(incident, ct);
        _duration.Record(
            clock.GetElapsedTime(started).TotalSeconds,
            new KeyValuePair<string, object?>("tenant_id", incident.TenantId.Value),
            new KeyValuePair<string, object?>("verdict", outcome.Verdict.Kind.ToString().ToLowerInvariant()),
            new KeyValuePair<string, object?>("decided_by", outcome.DecidedBy.ToString().ToLowerInvariant()));
        return outcome;
    }
}
