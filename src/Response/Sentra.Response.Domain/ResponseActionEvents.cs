namespace Sentra.Response.Domain;

/// <summary>The action may run: allowed by the guardrail policy, or by the analyst named in <paramref name="DecidedBy"/>.</summary>
public sealed record ResponseActionApproved(
    ResponseActionId ActionId, TenantId TenantId, IncidentId IncidentId, ResponseActionKind Kind, Entity Target, string Reason,
    DateTimeOffset DecidedAt, AnalystId? DecidedBy) : IDomainEvent;

/// <summary>
/// The action will not run: forbidden by the guardrail policy, or by the analyst named in <paramref name="DecidedBy"/>.
/// An expected outcome, and the end of the action.
/// </summary>
public sealed record ResponseActionBlocked(
    ResponseActionId ActionId, TenantId TenantId, IncidentId IncidentId, ResponseActionKind Kind, Entity Target, string Reason,
    DateTimeOffset DecidedAt, AnalystId? DecidedBy) : IDomainEvent;

/// <summary>The guardrail policy leaves the action to an analyst, who has until the approval deadline to decide.</summary>
public sealed record ResponseActionHeld(
    ResponseActionId ActionId, TenantId TenantId, IncidentId IncidentId, ResponseActionKind Kind, Entity Target, string Reason,
    DateTimeOffset DecidedAt, DateTimeOffset ApprovalDeadline) : IDomainEvent;

/// <summary>No analyst decided on the held action within the tenant's approval time limit: the end of the action.</summary>
public sealed record ResponseActionExpired(
    ResponseActionId ActionId, TenantId TenantId, IncidentId IncidentId, ResponseActionKind Kind, Entity Target, DateTimeOffset ExpiredAt)
    : IDomainEvent;

/// <summary>
/// The executor carried out the approved action: the end of the action. <paramref name="Report"/> is what the executor
/// said it did, such as the answer of the tenant's environment, for the audit log.
/// </summary>
public sealed record ResponseActionExecuted(
    ResponseActionId ActionId, TenantId TenantId, IncidentId IncidentId, ResponseActionKind Kind, Entity Target, string Report,
    DateTimeOffset ExecutedAt)
    : IDomainEvent;

/// <summary>
/// The executor could not carry out the approved action this time. With no attempt left the action is failed;
/// otherwise the executor is to be asked again. Stays inside the module: it is a step in the audit log.
/// </summary>
public sealed record ExecutionAttemptFailed(
    ResponseActionId ActionId, TenantId TenantId, int Attempt, int AttemptsLeft, string Reason, DateTimeOffset FailedAt) : IDomainEvent;

/// <summary>The executor could not carry out the approved action in the attempts allowed: the end of the action.</summary>
public sealed record ResponseActionFailed(
    ResponseActionId ActionId, TenantId TenantId, IncidentId IncidentId, ResponseActionKind Kind, Entity Target, string Reason,
    DateTimeOffset FailedAt) : IDomainEvent;
