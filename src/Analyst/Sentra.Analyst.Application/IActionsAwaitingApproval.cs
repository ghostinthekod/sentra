using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>A held response action as an analyst reads it in the list, and as the people watching are told of it.</summary>
public sealed record ListedHeldAction(
    Guid Id, Guid IncidentId, ResponseActionKind Kind, EntityKind EntityKind, string EntityId, string Reason, DateTimeOffset HeldAt,
    DateTimeOffset? ApprovalDeadline, HeldActionStatus Status, AnalystId? DecidedBy)
{
    public static ListedHeldAction Of(HeldResponseAction held) =>
        new(
            held.Id.Value, held.IncidentId.Value, held.Kind, held.Target.Kind, held.Target.Id, held.Reason, held.HeldAt,
            held.ApprovalDeadline, held.Status, held.DecidedBy);
}

/// <summary>The held response actions of a tenant that no analyst has decided on and that have not expired.</summary>
public interface IActionsAwaitingApproval
{
    /// <summary>The tenant's actions awaiting approval, the longest-waiting first. Only those of the tenant.</summary>
    Task<IReadOnlyList<ListedHeldAction>> OfTenantAsync(TenantId tenantId, CancellationToken ct);
}
