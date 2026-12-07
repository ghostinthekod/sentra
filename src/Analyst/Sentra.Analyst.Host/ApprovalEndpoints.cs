using Microsoft.AspNetCore.Http.HttpResults;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>
/// A held response action as the API gives it to the web app. <c>Status</c> is awaiting-approval, approved, rejected or expired;
/// <c>ApprovalDeadline</c> is null for an action announced before deadlines were.
/// </summary>
internal sealed record HeldActionResponse(
    Guid Id, Guid IncidentId, string Action, string EntityKind, string EntityId, string Reason, DateTimeOffset HeldAt,
    DateTimeOffset? ApprovalDeadline, HeldActionStatusResponse Status, string? DecidedBy)
{
    public static HeldActionResponse Of(ListedHeldAction action) =>
        new(
            action.Id, action.IncidentId, ActionText.Of(action.Kind), action.EntityKind.ToString().ToLowerInvariant(), action.EntityId,
            action.Reason, action.HeldAt, action.ApprovalDeadline, StatusOf(action.Status), action.DecidedBy?.Value);

    private static HeldActionStatusResponse StatusOf(HeldActionStatus status) => status switch
    {
        HeldActionStatus.AwaitingApproval => HeldActionStatusResponse.AwaitingApproval,
        HeldActionStatus.Approved => HeldActionStatusResponse.Approved,
        HeldActionStatus.Rejected => HeldActionStatusResponse.Rejected,
        HeldActionStatus.Expired => HeldActionStatusResponse.Expired,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "A status without a name."),
    };
}

/// <summary>The response actions of a tenant that wait for an analyst.</summary>
internal static class ApprovalEndpoints
{
    public static IEndpointRouteBuilder MapApprovalEndpoints(this IEndpointRouteBuilder routes)
    {
        var actions = routes.MapGroup("/tenants/{tenantId}/response-actions");
        actions.MapGet("/", ListAwaitingAsync);
        return routes;
    }

    private static async Task<Results<Ok<HeldActionResponse[]>, ValidationProblem>> ListAwaitingAsync(
        string tenantId, ITenantScope tenantScope, IActionsAwaitingApproval awaitingApproval, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var tenant = new TenantId(tenantId);
        tenantScope.Enter(tenant);
        var awaiting = await awaitingApproval.OfTenantAsync(tenant, ct);
        return TypedResults.Ok(awaiting.Select(HeldActionResponse.Of).ToArray());
    }
}
