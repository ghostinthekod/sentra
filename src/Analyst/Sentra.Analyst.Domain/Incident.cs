namespace Sentra.Analyst.Domain;

/// <summary>
/// What this module keeps of an incident to show it in the incident list and in its detail: who it is about, its alerts,
/// its latest triage and whether it was auto-resolved. The incident itself lives in the Incidents module, which decides all of that.
/// </summary>
public sealed class Incident
{
    private readonly List<IncidentAlert> _alerts = [];
    private readonly List<Lookup> _trail = [];
    private List<string> _reasons = [];

    private Incident(IncidentId id, TenantId tenantId, DateTimeOffset openedAt)
    {
        Id = id;
        TenantId = tenantId;
        OpenedAt = openedAt;
        ChangedAt = openedAt;
        Entity = null!;
    }

    public IncidentId Id { get; }

    public TenantId TenantId { get; }

    /// <summary>The user or device the incident is about.</summary>
    public Entity Entity { get; private set; }

    /// <summary>
    /// When the incident opened. For an incident whose opening this module never saw, when the first fact
    /// it did see happened: that fact does not carry the opening time.
    /// </summary>
    public DateTimeOffset OpenedAt { get; }

    /// <summary>The latest verdict. Null until the incident is triaged.</summary>
    public Verdict? Verdict { get; private set; }

    /// <summary>How sure triage was of the latest verdict, from 0 to 1.</summary>
    public double? Confidence { get; private set; }

    /// <summary>Why triage gave the latest verdict.</summary>
    public IReadOnlyList<string> Reasons => _reasons;

    /// <summary>What the triage agent looked up for the latest verdict, in order.</summary>
    public IReadOnlyList<Lookup> Trail => _trail;

    /// <summary>Who decided the latest verdict. Null until triaged, and when the announcement did not say.</summary>
    public TriageDecider? DecidedBy { get; private set; }

    /// <summary>When the latest triage happened. Null until the incident is triaged.</summary>
    public DateTimeOffset? TriagedAt { get; private set; }

    /// <summary>The incident's alerts that this module was told of, oldest first.</summary>
    public IReadOnlyList<IncidentAlert> Alerts => [.. _alerts.OrderBy(alert => alert.OccurredAt)];

    /// <summary>When a benign verdict closed the incident without a human. Null when that did not happen.</summary>
    public DateTimeOffset? AutoResolvedAt { get; private set; }

    /// <summary>When what the list shows of the incident last changed.</summary>
    public DateTimeOffset ChangedAt { get; private set; }

    public static Incident Open(IncidentId id, TenantId tenantId, Entity entity, DateTimeOffset openedAt) =>
        new(id, tenantId, openedAt) { Entity = entity };

    /// <summary>Takes a triage as a whole. Answers false for the triage the incident already has, told again.</summary>
    public bool RecordTriage(Triage triage)
    {
        if (TriagedAt == triage.At)
        {
            return false;
        }

        (Verdict, Confidence, DecidedBy, TriagedAt, ChangedAt) = (triage.Verdict, triage.Confidence, triage.DecidedBy, triage.At, triage.At);
        _reasons = [.. triage.Reasons];
        _trail.Clear();
        _trail.AddRange(triage.Trail);
        return true;
    }

    /// <summary>Takes an alert of the incident. Answers false for an alert it already holds.</summary>
    public bool AddAlert(IncidentAlert alert)
    {
        if (_alerts.Any(held => held.AlertId == alert.AlertId))
        {
            return false;
        }

        _alerts.Add(alert);
        return true;
    }

    /// <summary>Notes that the incident was auto-resolved. Answers false when it already was.</summary>
    public bool MarkAutoResolved(DateTimeOffset at)
    {
        if (AutoResolvedAt is not null)
        {
            return false;
        }

        AutoResolvedAt = at;
        ChangedAt = at;
        return true;
    }
}
