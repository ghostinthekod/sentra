using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Evaluation;

internal sealed record CaseEntity(EntityKind Kind, string Id);

internal sealed record CaseAlert(string Title, Severity Severity, int MinutesBefore);

internal sealed record CaseSignIn(int DaysBefore, string Country, string City);

internal sealed record CasePastIncident(int DaysBefore, IncidentStatus Status, VerdictKind? Verdict, IReadOnlyList<string> Alerts);

/// <summary>
/// One labelled incident of the evaluation set: its alerts, the history a lookup would find,
/// and the verdict a good triage gives.
/// </summary>
internal sealed record EvaluationCase(string Name, VerdictKind Expected, CaseEntity Entity, IReadOnlyList<CaseAlert> Alerts)
{
    /// <summary>The moment every case is told from. Fixed, so a run today reads the same as a run next month.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static readonly TenantId Tenant = new("evaluation");

    public IReadOnlyList<CaseSignIn> SignIns { get; init; } = [];

    public IReadOnlyList<CasePastIncident> PastIncidents { get; init; } = [];

    public Incident ToIncident()
    {
        var alerts = Alerts.OrderByDescending(alert => alert.MinutesBefore).Select(AsAlert).ToList();
        var incident = Incident.Open(IncidentId.New(), Tenant, new Entity(Entity.Kind, Entity.Id), alerts[0], TimeSpan.FromDays(1));
        foreach (var alert in alerts.Skip(1))
        {
            if (!incident.TryAdd(alert))
            {
                throw new InvalidDataException($"The alert '{alert.Title}' of '{Name}' does not fit its incident.");
            }
        }

        return incident;
    }

    private static IncidentAlert AsAlert(CaseAlert alert)
    {
        var at = Now.AddMinutes(-alert.MinutesBefore);
        return new IncidentAlert(new AlertId(Guid.CreateVersion7()), alert.Title, alert.Severity, at, at);
    }
}
