using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>Every domain event of a response action is a step of its life, and so one entry in the audit log.</summary>
internal static class AuditTranslation
{
    private const string GuardrailPolicy = "guardrail policy";
    private const string ApprovalTimeLimit = "approval time limit";
    private const string Executor = "executor";

    public static IEnumerable<AuditEntry> ToAuditEntries(this ResponseAction action) => action.DomainEvents.Select(ToAuditEntry);

    private static AuditEntry ToAuditEntry(IDomainEvent raised) => raised switch
    {
        ResponseActionApproved approved =>
            new(approved.TenantId, approved.ActionId, "approved", DecidedBy(approved.DecidedBy), approved.Reason, approved.DecidedAt),
        ResponseActionBlocked blocked =>
            new(blocked.TenantId, blocked.ActionId, "blocked", DecidedBy(blocked.DecidedBy), blocked.Reason, blocked.DecidedAt),
        ResponseActionHeld held => new(held.TenantId, held.ActionId, "held", GuardrailPolicy, held.Reason, held.DecidedAt),
        ResponseActionExpired expired => new(
            expired.TenantId, expired.ActionId, "expired", ApprovalTimeLimit, "No analyst decided within the approval time limit.",
            expired.ExpiredAt),
        _ => ToExecutionEntry(raised),
    };

    private static AuditEntry ToExecutionEntry(IDomainEvent raised) => raised switch
    {
        ResponseActionExecuted executed => new(
            executed.TenantId, executed.ActionId, "executed", Executor,
            $"Carried out on {ContractTranslation.ToContract(executed.Target.Kind)} {executed.Target.Id}. {executed.Report}", executed.ExecutedAt),
        ExecutionAttemptFailed attempt => new(
            attempt.TenantId, attempt.ActionId, "execution attempt failed", Executor,
            $"Attempt {attempt.Attempt} of {attempt.Attempt + attempt.AttemptsLeft}: {attempt.Reason}", attempt.FailedAt),
        ResponseActionFailed failed => new(failed.TenantId, failed.ActionId, "failed", Executor, failed.Reason, failed.FailedAt),
        _ => throw new ArgumentOutOfRangeException(nameof(raised), raised.GetType().Name, "A domain event without an audit entry."),
    };

    // Who decided: the analyst the event names, or else the tenant's guardrail policy.
    private static string DecidedBy(AnalystId? analyst) => analyst is { } named ? $"analyst {named}" : GuardrailPolicy;
}
