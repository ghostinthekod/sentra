using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;
using Sentra.ServiceDefaults;

namespace Sentra.Analyst.Host;

internal sealed record CloseRequest(string? Outcome);

/// <summary>What an analyst does with an escalation: claim it, close it. The analyst is the person who signed in.</summary>
internal static class EscalationWorkEndpoints
{
    public static IEndpointRouteBuilder MapEscalationWorkEndpoints(this IEndpointRouteBuilder routes)
    {
        var escalation = routes.MapGroup("/tenants/{tenantId}/escalations/{escalationId:guid}");
        escalation.MapPost("/claim", ClaimAsync);
        escalation.MapPost("/close", CloseAsync);
        return routes;
    }

    private static async Task<Results<NoContent, NotFound, ForbidHttpResult, ProblemHttpResult, ValidationProblem>> ClaimAsync(
        string tenantId, Guid escalationId, ClaimsPrincipal user, IOptions<SignInOptions> signIn, ClaimEscalationUseCase claim, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (SignedInAnalyst.Of(user, signIn.Value) is not { } analyst)
        {
            return TypedResults.Forbid();
        }

        var answer = await claim.ExecuteAsync(new TenantId(tenantId), new EscalationId(escalationId), analyst, ct);
        return answer switch
        {
            null => TypedResults.NotFound(),
            { Result: ClaimResult.Claimed } => TypedResults.NoContent(),
            _ => Refusals.Of(answer),
        };
    }

    private static async Task<Results<NoContent, NotFound, ForbidHttpResult, ProblemHttpResult, ValidationProblem>> CloseAsync(
        string tenantId, Guid escalationId, CloseRequest request, ClaimsPrincipal user, IOptions<SignInOptions> signIn,
        CloseEscalationUseCase close, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId, request.Outcome);
        if (errors.Count > 0 || OutcomeText.Parse(request.Outcome) is not { } outcome)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (SignedInAnalyst.Of(user, signIn.Value) is not { } analyst)
        {
            return TypedResults.Forbid();
        }

        var result = await close.ExecuteAsync(new TenantId(tenantId), new EscalationId(escalationId), analyst, outcome, ct);
        return result switch
        {
            null => TypedResults.NotFound(),
            CloseResult.Closed => TypedResults.NoContent(),
            _ => Refusals.Of(result.Value),
        };
    }
}
