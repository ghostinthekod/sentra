namespace Sentra.Response.Domain;

/// <summary>A change to the tenant's environment asked for by a malicious incident, with what the guardrail policy decided.
/// A held one moves on once: when an analyst approves or rejects it, or when its approval time limit passes.
/// An approved one moves on once more: when the executor carried it out, or could not in the attempts allowed.</summary>
public sealed class ResponseAction
{
    /// <summary>How often the executor is asked before the action counts as failed. A first value, not a product decision.</summary>
    public const int MaxExecutionAttempts = 3;

    private readonly List<IDomainEvent> _domainEvents = [];

    private ResponseAction(
        ResponseActionId id, TenantId tenantId, IncidentId incidentId, ResponseActionKind kind, Entity target, GuardrailDecision decision,
        DateTimeOffset requestedAt, TimeSpan approvalTimeLimit)
        : this(id, tenantId, incidentId, kind, StatusAfter(decision), requestedAt)
    {
        Target = target;
        Decision = decision;
        ApprovalDeadline = Status == ResponseActionStatus.AwaitingApproval ? requestedAt + approvalTimeLimit : null;
    }

    // Used when an action is loaded from the store, which fills in the target and the decision afterwards.
    private ResponseAction(
        ResponseActionId id, TenantId tenantId, IncidentId incidentId, ResponseActionKind kind, ResponseActionStatus status,
        DateTimeOffset requestedAt)
    {
        Id = id;
        TenantId = tenantId;
        IncidentId = incidentId;
        Kind = kind;
        Status = status;
        RequestedAt = requestedAt;
        Target = null!;
        Decision = null!;
    }

    public ResponseActionId Id { get; }

    public TenantId TenantId { get; }

    public IncidentId IncidentId { get; }

    public ResponseActionKind Kind { get; }

    /// <summary>The user or device the action changes.</summary>
    public Entity Target { get; private set; }

    public ResponseActionStatus Status { get; private set; }

    /// <summary>What the tenant's guardrail policy decided when the action was requested, and why.</summary>
    public GuardrailDecision Decision { get; private set; }

    public DateTimeOffset RequestedAt { get; }

    /// <summary>
    /// When a held action expires unless an analyst decides first: the instant the command that expires it is scheduled for.
    /// That command is the timer; the action does not check the clock against this, because the clocks of two replicas
    /// can differ by more than the moment between them. Null for an action the policy decided itself.
    /// </summary>
    public DateTimeOffset? ApprovalDeadline { get; private set; }

    /// <summary>Whether the executor is still to carry out the action: it is approved, and neither executed nor failed.</summary>
    public bool AwaitsExecution => Status == ResponseActionStatus.Approved;

    /// <summary>How many times the executor tried to carry out the action and could not.</summary>
    public int ExecutionAttempts { get; private set; }

    /// <summary>
    /// Moves on with every transition and every counted attempt. The store refuses to save a change made to an older version,
    /// so of a decision and a timeout handled at the same moment one wins.
    /// </summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    /// <summary>
    /// Requests the action that answers a malicious incident about this target, for the policy's tenant.
    /// The policy decides at once: an action never exists without a decision.
    /// </summary>
    public static ResponseAction Request(
        ResponseActionId id, IncidentId incidentId, Entity target, GuardrailPolicy policy, DateTimeOffset at)
    {
        var kind = KindThatAnswers(target);
        var action = new ResponseAction(
            id, policy.TenantId, incidentId, kind, target, policy.Decide(kind, target), at, policy.ApprovalTimeLimit);
        action._domainEvents.Add(action.Announcement());
        return action;
    }

    /// <summary>An analyst allows a held action: it may run.</summary>
    public ApprovalResult Approve(AnalystId analyst, DateTimeOffset at) =>
        Decide(
            ResponseActionStatus.Approved,
            new ResponseActionApproved(Id, TenantId, IncidentId, Kind, Target, $"Approved by analyst {analyst}.", at, analyst));

    /// <summary>An analyst forbids a held action: the end of the action.</summary>
    public ApprovalResult Reject(AnalystId analyst, DateTimeOffset at) =>
        Decide(
            ResponseActionStatus.Blocked,
            new ResponseActionBlocked(Id, TenantId, IncidentId, Kind, Target, $"Rejected by analyst {analyst}.", at, analyst));

    /// <summary>The approval time limit passed with no decision: the end of the action.</summary>
    public ApprovalResult Expire(DateTimeOffset at) =>
        Leave(ResponseActionStatus.Expired, new ResponseActionExpired(Id, TenantId, IncidentId, Kind, Target, at))
            ? ApprovalResult.Expired
            : ApprovalResult.NotAwaitingApproval;

    /// <summary>The executor carried out the approved action, and reported what it did: the end of the action.</summary>
    public ExecutionResult RecordExecution(string report, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(report);
        if (!AwaitsExecution)
        {
            return ExecutionResult.NotApproved;
        }

        MoveOn(ResponseActionStatus.Executed, new ResponseActionExecuted(Id, TenantId, IncidentId, Kind, Target, report, at));
        return ExecutionResult.Executed;
    }

    /// <summary>The executor could not carry out the approved action. With no attempt left, that is the end of the action.</summary>
    public ExecutionResult RecordFailedAttempt(string reason, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (!AwaitsExecution)
        {
            return ExecutionResult.NotApproved;
        }

        ExecutionAttempts++;
        var attemptsLeft = MaxExecutionAttempts - ExecutionAttempts;
        _domainEvents.Add(new ExecutionAttemptFailed(Id, TenantId, ExecutionAttempts, attemptsLeft, reason, at));
        if (attemptsLeft > 0)
        {
            Version++;
            return ExecutionResult.AttemptFailed;
        }

        MoveOn(ResponseActionStatus.Failed, new ResponseActionFailed(Id, TenantId, IncidentId, Kind, Target, reason, at));
        return ExecutionResult.Failed;
    }

    private ApprovalResult Decide(ResponseActionStatus status, IDomainEvent announcement) =>
        Leave(status, announcement) ? ApprovalResult.Decided : ApprovalResult.NotAwaitingApproval;

    // Only an action that awaits approval moves on, and only once: of decision and timeout the first stands.
    private bool Leave(ResponseActionStatus status, IDomainEvent announcement)
    {
        if (Status != ResponseActionStatus.AwaitingApproval)
        {
            return false;
        }

        MoveOn(status, announcement);
        return true;
    }

    private void MoveOn(ResponseActionStatus status, IDomainEvent announcement)
    {
        Status = status;
        Version++;
        _domainEvents.Add(announcement);
    }

    private static ResponseActionKind KindThatAnswers(Entity target) => target.Kind switch
    {
        EntityKind.Device => ResponseActionKind.IsolateDevice,
        EntityKind.User => ResponseActionKind.DisableUser,
        _ => throw new ArgumentOutOfRangeException(nameof(target), target.Kind, "No response action answers this kind of entity."),
    };

    private static ResponseActionStatus StatusAfter(GuardrailDecision decision) => decision.Outcome switch
    {
        GuardrailOutcome.Approved => ResponseActionStatus.Approved,
        GuardrailOutcome.Blocked => ResponseActionStatus.Blocked,
        _ => ResponseActionStatus.AwaitingApproval,
    };

    private IDomainEvent Announcement() => Status switch
    {
        ResponseActionStatus.Approved => new ResponseActionApproved(Id, TenantId, IncidentId, Kind, Target, Decision.Reason, RequestedAt, DecidedBy: null),
        ResponseActionStatus.Blocked => new ResponseActionBlocked(Id, TenantId, IncidentId, Kind, Target, Decision.Reason, RequestedAt, DecidedBy: null),
        _ => new ResponseActionHeld(Id, TenantId, IncidentId, Kind, Target, Decision.Reason, RequestedAt, ApprovalDeadline!.Value),
    };
}
