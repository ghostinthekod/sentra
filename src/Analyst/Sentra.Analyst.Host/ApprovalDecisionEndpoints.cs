using Microsoft.AspNetCore.Http.HttpResults;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>The analyst is named in the request until analysts sign in (ticket 28).</summary>
internal sealed record DecisionRequest(string? Analyst);

/// <summary>What an analyst decides about a response action held for approval: approve it, reject it.</summary>
internal static class ApprovalDecisionEndpoints
{
    public static IEndpointRouteBuilder MapApprovalDecisionEndpoints(this IEndpointRouteBuilder routes)
    {
        var action = routes.MapGroup("/tenants/{tenantId}/response-actions/{actionId:guid}");
        action.MapPost("/approve", ApproveAsync);
        action.MapPost("/reject", RejectAsync);
        return routes;
    }

    private static Task<Results<NoContent, NotFound, ProblemHttpResult, ValidationProblem>> ApproveAsync(
        string tenantId, Guid actionId, DecisionRequest request, DecideApprovalUseCase decide, CancellationToken ct) =>
        DecideAsync(tenantId, actionId, request, ApprovalDecision.Approved, decide, ct);

    private static Task<Results<NoContent, NotFound, ProblemHttpResult, ValidationProblem>> RejectAsync(
        string tenantId, Guid actionId, DecisionRequest request, DecideApprovalUseCase decide, CancellationToken ct) =>
        DecideAsync(tenantId, actionId, request, ApprovalDecision.Rejected, decide, ct);

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult, ValidationProblem>> DecideAsync(
        string tenantId, Guid actionId, DecisionRequest request, ApprovalDecision decision, DecideApprovalUseCase decide, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId, request.Analyst);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var answer = await decide.ExecuteAsync(new TenantId(tenantId), new ResponseActionId(actionId), new AnalystId(request.Analyst!), decision, ct);
        return answer switch
        {
            null => TypedResults.NotFound(),
            { Result: DecideResult.Decided } => TypedResults.NoContent(),
            _ => Refusals.Of(answer),
        };
    }
}
