namespace Sentra.Analyst.Domain;

/// <summary>
/// A response action the tenant's guardrail policy held for approval, as the analyst sees it.
/// The action itself lives in the Response module; this is what an analyst needs to decide on it, and the decision.
/// </summary>
public sealed class HeldResponseAction
{
    private readonly List<IDomainEvent> _domainEvents = [];

    private HeldResponseAction(
        ResponseActionId id, TenantId tenantId, IncidentId incidentId, ResponseActionKind kind, Entity target, string reason,
        DateTimeOffset heldAt)
        : this(id, tenantId, incidentId, kind, reason, heldAt)
    {
        Target = target;
    }

    // Used when a held action is loaded from the store, which fills in the target afterwards.
    private HeldResponseAction(
        ResponseActionId id, TenantId tenantId, IncidentId incidentId, ResponseActionKind kind, string reason, DateTimeOffset heldAt)
    {
        Id = id;
        TenantId = tenantId;
        IncidentId = incidentId;
        Kind = kind;
        Target = null!;
        Reason = reason;
        HeldAt = heldAt;
    }

    /// <summary>The id of the response action in the Response module.</summary>
    public ResponseActionId Id { get; }

    public TenantId TenantId { get; }

    public IncidentId IncidentId { get; }

    public ResponseActionKind Kind { get; }

    /// <summary>The user or device the action would change.</summary>
    public Entity Target { get; private set; }

    /// <summary>Why the guardrail policy left the action to an analyst.</summary>
    public string Reason { get; }

    public DateTimeOffset HeldAt { get; }

    /// <summary>When the approval time limit passes, as the Response module announced it. Null when the announcement did not say.</summary>
    public DateTimeOffset? ApprovalDeadline { get; private set; }

    /// <summary>What an analyst decided. Null while the action awaits approval.</summary>
    public ApprovalDecision? Decision { get; private set; }

    public AnalystId? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>When the Response module expired the action for want of a decision. Null while it has not.</summary>
    public DateTimeOffset? ExpiredAt { get; private set; }

    /// <summary>
    /// Moves on with the decision and with the expiry. The store refuses to save a change made to an older version,
    /// so of two analysts who decide at the same moment one wins, and a decision does not overwrite an expiry.
    /// </summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    /// <summary>Expired whenever the Response module expired the action, whatever was decided here; its word stands.</summary>
    public HeldActionStatus Status => (ExpiredAt, Decision) switch
    {
        ({ }, _) => HeldActionStatus.Expired,
        (null, ApprovalDecision.Approved) => HeldActionStatus.Approved,
        (null, ApprovalDecision.Rejected) => HeldActionStatus.Rejected,
        _ => HeldActionStatus.AwaitingApproval,
    };

    public static HeldResponseAction Hold(
        ResponseActionId id, TenantId tenantId, IncidentId incidentId, ResponseActionKind kind, Entity target, string reason,
        DateTimeOffset heldAt, DateTimeOffset? approvalDeadline)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new HeldResponseAction(id, tenantId, incidentId, kind, target, reason, heldAt) { ApprovalDeadline = approvalDeadline };
    }

    /// <summary>
    /// Records an analyst's approval or rejection. A held action is decided once: the first decision stands.
    /// An expired one is no longer decided on.
    /// </summary>
    public DecideResult Decide(ApprovalDecision decision, AnalystId analyst, DateTimeOffset at)
    {
        if (ExpiredAt is not null)
        {
            return DecideResult.Expired;
        }

        if (Decision is not null)
        {
            return DecideResult.AlreadyDecided;
        }

        Decision = decision;
        DecidedBy = analyst;
        DecidedAt = at;
        Version++;
        _domainEvents.Add(new ApprovalDecided(Id, TenantId, Target, decision, analyst, at));
        return DecideResult.Decided;
    }

    /// <summary>
    /// Records that the Response module expired the action. Its word stands, also over a decision recorded here
    /// that reached it too late. Answers whether this changed anything: an action expires once.
    /// </summary>
    public bool Expire(DateTimeOffset at)
    {
        if (ExpiredAt is not null)
        {
            return false;
        }

        ExpiredAt = at;
        Version++;
        return true;
    }
}
