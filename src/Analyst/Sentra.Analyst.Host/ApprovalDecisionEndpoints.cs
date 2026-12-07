using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;
using Sentra.ServiceDefaults;

namespace Sentra.Analyst.Host;

/// <summary>
/// What an analyst decides about a response action held for approval: approve it, reject it. The analyst is the person
/// who signed in.
/// </summary>
internal static class ApprovalDecisionEndpoints
{
    public static IEndpointRouteBuilder MapApprovalDecisionEndpoints(this IEndpointRouteBuilder routes)
    {
        var action = routes.MapGroup("/tenants/{tenantId}/response-actions/{actionId:guid}");
        action.MapPost("/approve", ApproveAsync);
        action.MapPost("/reject", RejectAsync);
        return routes;
    }

    private static Task<Results<NoContent, NotFound, ForbidHttpResult, ProblemHttpResult, ValidationProblem>> ApproveAsync(
        string tenantId, Guid actionId, ClaimsPrincipal user, IOptions<SignInOptions> signIn, DecideApprovalUseCase decide, CancellationToken ct) =>
        DecideAsync(tenantId, actionId, SignedInAnalyst.Of(user, signIn.Value), ApprovalDecision.Approved, decide, ct);

    private static Task<Results<NoContent, NotFound, ForbidHttpResult, ProblemHttpResult, ValidationProblem>> RejectAsync(
        string tenantId, Guid actionId, ClaimsPrincipal user, IOptions<SignInOptions> signIn, DecideApprovalUseCase decide, CancellationToken ct) =>
        DecideAsync(tenantId, actionId, SignedInAnalyst.Of(user, signIn.Value), ApprovalDecision.Rejected, decide, ct);

    private static async Task<Results<NoContent, NotFound, ForbidHttpResult, ProblemHttpResult, ValidationProblem>> DecideAsync(
        string tenantId, Guid actionId, AnalystId? analyst, ApprovalDecision decision, DecideApprovalUseCase decide, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (analyst is not { } decidedBy)
        {
            return TypedResults.Forbid();
        }

        var answer = await decide.ExecuteAsync(new TenantId(tenantId), new ResponseActionId(actionId), decidedBy, decision, ct);
        return answer switch
        {
            null => TypedResults.NotFound(),
            { Result: DecideResult.Decided } => TypedResults.NoContent(),
            _ => Refusals.Of(answer),
        };
    }
}
