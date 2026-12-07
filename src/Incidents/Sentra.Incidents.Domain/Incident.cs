namespace Sentra.Incidents.Domain;

/// <summary>Alerts about one entity in one tenant, received within a time window.</summary>
public sealed class Incident
{
    private readonly List<IncidentAlert> _alerts = [];
    private readonly List<Lookup> _trail = [];
    private readonly List<IDomainEvent> _domainEvents = [];

    private Incident(IncidentId id, TenantId tenantId, Entity entity, DateTimeOffset openedAt, DateTimeOffset windowEndsAt)
        : this(id, tenantId, openedAt, windowEndsAt)
    {
        Entity = entity;
    }

    // Used when an incident is loaded from the store, which fills in the entity afterwards.
    private Incident(IncidentId id, TenantId tenantId, DateTimeOffset openedAt, DateTimeOffset windowEndsAt)
    {
        Id = id;
        TenantId = tenantId;
        Entity = null!;
        OpenedAt = openedAt;
        WindowEndsAt = windowEndsAt;
    }

    public IncidentId Id { get; }

    public TenantId TenantId { get; }

    public Entity Entity { get; private set; }

    public DateTimeOffset OpenedAt { get; }

    /// <summary>Fixed when the incident opens, so a later change of the configured window leaves it alone.</summary>
    public DateTimeOffset WindowEndsAt { get; }

    public IncidentStatus Status { get; private set; }

    /// <summary>The latest verdict; none until the incident has been triaged.</summary>
    public Verdict? Verdict { get; private set; }

    /// <summary>Who decided the latest verdict. Null until the incident is triaged.</summary>
    public TriageDecider? DecidedBy { get; private set; }

    /// <summary>When a suspicious verdict first handed the incident to an analyst; none while it never was.</summary>
    public DateTimeOffset? EscalatedAt { get; private set; }

    /// <summary>When a malicious verdict first asked for a response action. Null until then.</summary>
    public DateTimeOffset? ResponseRequestedAt { get; private set; }

    /// <summary>How many alerts the incident held when the latest verdict was given.</summary>
    public int? TriagedAlertCount { get; private set; }

    /// <summary>
    /// Moves on with every change. The store refuses to save a change made to an older version,
    /// so an alert and a verdict that arrive at the same moment cannot both be applied to the same state.
    /// </summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<IncidentAlert> Alerts => _alerts;

    /// <summary>When the story began: the earliest moment any of the alerts occurred. What happened before it is the entity's history.</summary>
    public DateTimeOffset FirstOccurrence => _alerts.Min(alert => alert.OccurredAt);

    /// <summary>What the triage agent looked up for the latest verdict, in order. Empty when the rules decided.</summary>
    public IReadOnlyList<Lookup> Trail => _trail;

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    public static Incident Open(IncidentId id, TenantId tenantId, Entity entity, IncidentAlert firstAlert, TimeSpan window)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);

        var incident = new Incident(id, tenantId, entity, firstAlert.ReceivedAt, firstAlert.ReceivedAt + window);
        incident._alerts.Add(firstAlert);
        incident._domainEvents.Add(
            new IncidentOpened(id, tenantId, entity, firstAlert.AlertId, incident.OpenedAt, incident.WindowEndsAt));
        incident._domainEvents.Add(new AlertJoinedIncident(id, tenantId, firstAlert.AlertId, 1));
        return incident;
    }

    /// <summary>Takes the alert when it belongs to this incident. A refusal tells the caller to open a new incident.</summary>
    public bool TryAdd(IncidentAlert alert)
    {
        if (_alerts.Any(known => known.AlertId == alert.AlertId))
        {
            return true;
        }

        if (Status == IncidentStatus.Resolved || alert.ReceivedAt < OpenedAt || alert.ReceivedAt >= WindowEndsAt)
        {
            return false;
        }

        _alerts.Add(alert);
        _domainEvents.Add(new AlertJoinedIncident(Id, TenantId, alert.AlertId, _alerts.Count));
        Version++;
        return true;
    }

    /// <summary>Whether a triage that was due when the incident held this many alerts should still run.</summary>
    public bool AwaitsTriageOf(int alertCount) =>
        Status == IncidentStatus.Open && _alerts.Count == alertCount && TriagedAlertCount != alertCount;

    /// <summary>
    /// Records the verdict of a triage of this many alerts, with the trail that led to it and who decided.
    /// A triage that is no longer awaited is refused.
    /// </summary>
    public bool TryRecordVerdict(Verdict verdict, IReadOnlyList<Lookup> trail, TriageDecider decidedBy, int alertCount, DateTimeOffset at)
    {
        if (!AwaitsTriageOf(alertCount))
        {
            return false;
        }

        Verdict = verdict;
        DecidedBy = decidedBy;
        _trail.Clear();
        _trail.AddRange(trail);
        TriagedAlertCount = alertCount;
        Version++;
        _domainEvents.Add(new IncidentTriaged(Id, TenantId, Entity, verdict, at));
        ActOn(verdict, at);
        return true;
    }

    private void ActOn(Verdict verdict, DateTimeOffset at)
    {
        switch (verdict.Kind)
        {
            case VerdictKind.Benign:
                Resolve(at);
                break;
            case VerdictKind.Suspicious:
                Escalate(verdict, at);
                break;
            case VerdictKind.Malicious:
                RequestResponse(verdict, at);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(verdict), verdict.Kind, "No rule says what follows this kind of verdict.");
        }
    }

    private void Resolve(DateTimeOffset at)
    {
        Status = IncidentStatus.Resolved;
        _domainEvents.Add(new IncidentAutoResolved(Id, TenantId, Entity, at));
    }

    // An analyst is asked once: a later suspicious verdict on the same incident adds nothing for them to pick up.
    private void Escalate(Verdict verdict, DateTimeOffset at)
    {
        if (EscalatedAt is null)
        {
            EscalatedAt = at;
            _domainEvents.Add(new IncidentEscalated(Id, TenantId, Entity, verdict, at));
        }
    }

    // One incident, one answer: a later malicious verdict on the same incident asks for nothing more.
    private void RequestResponse(Verdict verdict, DateTimeOffset at)
    {
        if (ResponseRequestedAt is null)
        {
            ResponseRequestedAt = at;
            _domainEvents.Add(new ResponseActionRequested(Id, TenantId, Entity, verdict, at));
        }
    }
}
