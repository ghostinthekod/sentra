using Microsoft.AspNetCore.Http.HttpResults;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>An escalation as the API gives it to the web app.</summary>
internal sealed record EscalationResponse(
    Guid Id, Guid IncidentId, string EntityKind, string EntityId, double Confidence, IReadOnlyList<string> Reasons, DateTimeOffset EscalatedAt,
    string? ClaimedBy);

internal static class EscalationEndpoints
{
    public static IEndpointRouteBuilder MapEscalationEndpoints(this IEndpointRouteBuilder routes)
    {
        var escalations = routes.MapGroup("/tenants/{tenantId}/escalations");
        escalations.MapGet("/", ListOpenAsync);
        return routes;
    }

    private static async Task<Results<Ok<EscalationResponse[]>, ValidationProblem>> ListOpenAsync(
        string tenantId, ITenantScope tenantScope, IOpenEscalations openEscalations, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var tenant = new TenantId(tenantId);
        tenantScope.Enter(tenant);
        var open = await openEscalations.OfTenantAsync(tenant, ct);
        return TypedResults.Ok(open.Select(AsResponse).ToArray());
    }

    private static EscalationResponse AsResponse(OpenEscalation escalation) =>
        new(
            escalation.Id, escalation.IncidentId, escalation.EntityKind.ToString().ToLowerInvariant(), escalation.EntityId,
            escalation.Confidence, escalation.Reasons, escalation.EscalatedAt, escalation.ClaimedBy);
}
