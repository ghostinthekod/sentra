namespace Sentra.Analyst.Domain;

/// <summary>An incident handed to a human analyst, with what the triage knew when it gave up deciding alone.</summary>
public sealed class Escalation
{
    private readonly List<string> _reasons = [];
    private readonly List<IDomainEvent> _domainEvents = [];

    private Escalation(EscalationId id, TenantId tenantId, IncidentId incidentId, Entity entity, double confidence, DateTimeOffset escalatedAt)
        : this(id, tenantId, incidentId, confidence, escalatedAt)
    {
        Entity = entity;
    }

    // Used when an escalation is loaded from the store, which fills in the entity afterwards.
    private Escalation(EscalationId id, TenantId tenantId, IncidentId incidentId, double confidence, DateTimeOffset escalatedAt)
    {
        Id = id;
        TenantId = tenantId;
        IncidentId = incidentId;
        Entity = null!;
        Confidence = confidence;
        EscalatedAt = escalatedAt;
    }

    public EscalationId Id { get; }

    public TenantId TenantId { get; }

    public IncidentId IncidentId { get; }

    public Entity Entity { get; private set; }

    /// <summary>How sure the triage was of the verdict that escalated the incident, from 0 to 1.</summary>
    public double Confidence { get; }

    /// <summary>Why the triage called the incident suspicious: where the analyst starts.</summary>
    public IReadOnlyList<string> Reasons => _reasons;

    public DateTimeOffset EscalatedAt { get; }

    public EscalationStatus Status { get; private set; }

    /// <summary>The analyst who took the escalation on, so that colleagues see it is being handled.</summary>
    public AnalystId? ClaimedBy { get; private set; }

    public DateTimeOffset? ClaimedAt { get; private set; }

    public EscalationOutcome? Outcome { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>
    /// Moves on with every change. The store refuses to save a change made to an older version,
    /// so of two analysts who claim at the same moment one wins.
    /// </summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    public static Escalation Open(
        EscalationId id, TenantId tenantId, IncidentId incidentId, Entity entity, double confidence, IReadOnlyList<string> reasons,
        DateTimeOffset escalatedAt)
    {
        if (double.IsNaN(confidence))
        {
            throw new ArgumentOutOfRangeException(nameof(confidence), confidence, "A confidence is a number from 0 to 1.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(confidence, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(confidence, 1);
        if (reasons.Count == 0)
        {
            throw new ArgumentException("An escalation gives the analyst at least one reason.", nameof(reasons));
        }

        var escalation = new Escalation(id, tenantId, incidentId, entity, confidence, escalatedAt);
        escalation._reasons.AddRange(reasons);
        return escalation;
    }

    /// <summary>Takes the escalation on for an analyst. An escalation has one analyst, the first to claim it.</summary>
    public ClaimResult Claim(AnalystId analyst, DateTimeOffset at)
    {
        if (Status == EscalationStatus.Closed)
        {
            return ClaimResult.Closed;
        }

        if (ClaimedBy is { } holder)
        {
            return holder == analyst ? ClaimResult.Claimed : ClaimResult.ClaimedByAnother;
        }

        ClaimedBy = analyst;
        ClaimedAt = at;
        Version++;
        return ClaimResult.Claimed;
    }

    /// <summary>Ends the escalation with what its analyst found. Only the analyst who claimed it may close it, once.</summary>
    public CloseResult Close(AnalystId analyst, EscalationOutcome outcome, DateTimeOffset at)
    {
        if (Status == EscalationStatus.Closed)
        {
            return CloseResult.AlreadyClosed;
        }

        if (ClaimedBy != analyst)
        {
            return CloseResult.NotClaimedByThisAnalyst;
        }

        Status = EscalationStatus.Closed;
        Outcome = outcome;
        ClosedAt = at;
        Version++;
        _domainEvents.Add(new EscalationClosed(Id, TenantId, IncidentId, Entity, outcome, analyst, at));
        return CloseResult.Closed;
    }
}
