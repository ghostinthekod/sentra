using Sentra.Contracts;
using Sentra.Response.Domain;
using Domain = Sentra.Response.Domain;
using Messages = Sentra.Contracts;

namespace Sentra.Response.Application;

/// <summary>The one place where this module's domain types and the messages between modules meet (ADR 0009).</summary>
internal static class ContractTranslation
{
    private const string UserKind = "user";
    private const string DeviceKind = "device";

    public static Domain.TenantId ToDomainTenantId(this RequestResponseAction command) => new(command.TenantId.Value);

    public static IncidentId ToIncidentId(this RequestResponseAction command) => new(command.IncidentId);

    public static Entity ToTarget(this RequestResponseAction command) => new(ToEntityKind(command.EntityKind), command.EntityId);

    public static Domain.TenantId ToDomainTenantId(this ApprovalDecided decided) => new(decided.TenantId.Value);

    public static ResponseActionId ToActionId(this ApprovalDecided decided) => new(decided.ActionId);

    /// <summary>Has the action take the analyst's decision. A decision this module does not know is a broken contract.</summary>
    public static ApprovalResult ApplyTo(this ApprovalDecided decided, ResponseAction action) => decided.Decision switch
    {
        ApprovalDecisions.Approved => action.Approve(new AnalystId(decided.DecidedBy), decided.DecidedAt),
        ApprovalDecisions.Rejected => action.Reject(new AnalystId(decided.DecidedBy), decided.DecidedAt),
        _ => throw new ArgumentOutOfRangeException(nameof(decided), decided.Decision, "The contract knows the decisions 'approved' and 'rejected'."),
    };

    /// <summary>The messages to other modules that the action's events stand for.</summary>
    public static IEnumerable<OutgoingMessage> ToMessagesForOtherModules(this ResponseAction action) =>
        action.DomainEvents.Select(ToMessageForOtherModules).OfType<OutgoingMessage>();

    private static OutgoingMessage? ToMessageForOtherModules(IDomainEvent raised) => raised switch
    {
        Domain.ResponseActionApproved approved => Addressed(
            approved.TenantId, approved.Target,
            (tenantId, kind) => new Messages.ResponseActionApproved(
                tenantId, approved.ActionId.Value, approved.IncidentId.Value, ToContract(approved.Kind), kind, approved.Target.Id,
                approved.Reason, approved.DecidedAt)),
        Domain.ResponseActionBlocked blocked => Addressed(
            blocked.TenantId, blocked.Target,
            (tenantId, kind) => new Messages.ResponseActionBlocked(
                tenantId, blocked.ActionId.Value, blocked.IncidentId.Value, ToContract(blocked.Kind), kind, blocked.Target.Id,
                blocked.Reason, blocked.DecidedAt)),
        Domain.ResponseActionHeld held => Addressed(
            held.TenantId, held.Target,
            (tenantId, kind) => new Messages.ResponseActionHeld(
                tenantId, held.ActionId.Value, held.IncidentId.Value, ToContract(held.Kind), kind, held.Target.Id,
                held.Reason, held.DecidedAt, held.ApprovalDeadline)),
        Domain.ResponseActionExpired expired => Addressed(
            expired.TenantId, expired.Target,
            (tenantId, kind) => new Messages.ResponseActionExpired(
                tenantId, expired.ActionId.Value, expired.IncidentId.Value, ToContract(expired.Kind), kind, expired.Target.Id,
                expired.ExpiredAt)),
        _ => ToExecutionMessage(raised),
    };

    private static OutgoingMessage? ToExecutionMessage(IDomainEvent raised) => raised switch
    {
        Domain.ResponseActionExecuted executed => Addressed(
            executed.TenantId, executed.Target,
            (tenantId, kind) => new Messages.ResponseActionExecuted(
                tenantId, executed.ActionId.Value, executed.IncidentId.Value, ToContract(executed.Kind), kind, executed.Target.Id,
                executed.ExecutedAt)),
        Domain.ResponseActionFailed failed => Addressed(
            failed.TenantId, failed.Target,
            (tenantId, kind) => new Messages.ResponseActionFailed(
                tenantId, failed.ActionId.Value, failed.IncidentId.Value, ToContract(failed.Kind), kind, failed.Target.Id,
                failed.Reason, failed.FailedAt)),

        // One failed attempt is a step in the audit log and stays inside the module; other modules hear how the action ended.
        ExecutionAttemptFailed => null,
        _ => throw new ArgumentOutOfRangeException(nameof(raised), raised.GetType().Name, "A domain event without a translation."),
    };

    private static OutgoingMessage Addressed(Domain.TenantId tenantId, Entity target, Func<Messages.TenantId, string, object> message)
    {
        var messageTenantId = new Messages.TenantId(tenantId.Value);
        var kind = ToContract(target.Kind);
        return OutgoingMessage.ToOtherModules(message(messageTenantId, kind), EntityPartitionKey.For(messageTenantId, kind, target.Id));
    }

    public static string ToContract(EntityKind kind) => kind switch
    {
        EntityKind.User => UserKind,
        EntityKind.Device => DeviceKind,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "An entity kind without a name in the contract."),
    };

    private static string ToContract(ResponseActionKind kind) => kind switch
    {
        ResponseActionKind.IsolateDevice => ResponseActions.IsolateDevice,
        ResponseActionKind.DisableUser => ResponseActions.DisableUser,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A response action without a name in the contract."),
    };

    // An entity kind this module does not know is a broken contract, not an expected outcome.
    private static EntityKind ToEntityKind(string kind) => kind switch
    {
        UserKind => EntityKind.User,
        DeviceKind => EntityKind.Device,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The contract knows the entity kinds 'user' and 'device'."),
    };
}
