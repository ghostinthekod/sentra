using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Sentra.Contracts;
using Sentra.Projections.Persistence;

namespace Sentra.Projections.Metrics;

/// <summary>A tenant's numbers as an API gives them. The average time to verdict is in seconds, or null while no incident has one.</summary>
public sealed record TenantMetricsResponse(int IncidentsOpened, int Benign, int Suspicious, int Malicious, double? AverageSecondsToVerdict)
{
    public static TenantMetricsResponse Of(TenantMetrics metrics) =>
        new(metrics.IncidentsOpened, metrics.Benign, metrics.Suspicious, metrics.Malicious, metrics.AverageTimeToVerdict?.TotalSeconds);
}

/// <summary>The read side of the Projections module, mapped into the host that serves it (ADR 0022).</summary>
public static class TenantMetricsEndpoints
{
    public static IEndpointRouteBuilder MapTenantMetricsEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/tenants/{tenantId}/metrics", OfTenantAsync).WithName("GetTenantMetrics");
        return routes;
    }

    private static async Task<Results<Ok<TenantMetricsResponse>, ValidationProblem>> OfTenantAsync(
        string tenantId, TenantScope tenantScope, TenantMetricsQuery query, CancellationToken ct)
    {
        if (!TenantId.IsValid(tenantId))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["tenantId"] = [$"A tenant id is not blank and has at most {TenantId.MaxLength} characters."],
            });
        }

        var tenant = new TenantId(tenantId);
        tenantScope.Enter(tenant);
        return TypedResults.Ok(TenantMetricsResponse.Of(await query.OfTenantAsync(tenant, ct)));
    }
}
