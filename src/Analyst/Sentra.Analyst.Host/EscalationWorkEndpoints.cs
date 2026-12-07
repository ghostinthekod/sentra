using Microsoft.AspNetCore.Http.HttpResults;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>The analyst is named in the request until analysts sign in (ticket 28).</summary>
internal sealed record ClaimRequest(string? Analyst);

internal sealed record CloseRequest(string? Analyst, string? Outcome);

/// <summary>What an analyst does with an escalation: claim it, close it.</summary>
internal static class EscalationWorkEndpoints
{
    public static IEndpointRouteBuilder MapEscalationWorkEndpoints(this IEndpointRouteBuilder routes)
    {
        var escalation = routes.MapGroup("/tenants/{tenantId}/escalations/{escalationId:guid}");
        escalation.MapPost("/claim", ClaimAsync);
        escalation.MapPost("/close", CloseAsync);
        return routes;
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult, ValidationProblem>> ClaimAsync(
        string tenantId, Guid escalationId, ClaimRequest request, ClaimEscalationUseCase claim, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId, request.Analyst);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var answer = await claim.ExecuteAsync(new TenantId(tenantId), new EscalationId(escalationId), new AnalystId(request.Analyst!), ct);
        return answer switch
        {
            null => TypedResults.NotFound(),
            { Result: ClaimResult.Claimed } => TypedResults.NoContent(),
            _ => Refusals.Of(answer),
        };
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult, ValidationProblem>> CloseAsync(
        string tenantId, Guid escalationId, CloseRequest request, CloseEscalationUseCase close, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId, request.Analyst, request.Outcome);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var result = await close.ExecuteAsync(
            new TenantId(tenantId), new EscalationId(escalationId), new AnalystId(request.Analyst!), OutcomeText.Parse(request.Outcome)!.Value, ct);
        return result switch
        {
            null => TypedResults.NotFound(),
            CloseResult.Closed => TypedResults.NoContent(),
            _ => Refusals.Of(result.Value),
        };
    }
}
