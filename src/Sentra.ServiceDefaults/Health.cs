using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace Sentra.ServiceDefaults;

/// <summary>
/// What a cluster asks every Sentra host (ticket 31): alive, so a stuck process is restarted, and ready, so traffic and
/// a rolling update wait for a host that can reach its database.
/// </summary>
public static class Health
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    private const string Live = "live";
    private const string Ready = "ready";

    public static TBuilder AddSentraHealthChecks<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var database = builder.Configuration.GetConnectionString("sentra")
            ?? throw new InvalidOperationException("The connection string 'sentra' is missing.");

        builder.Services.AddHealthChecks()
            .AddCheck("process", () => HealthCheckResult.Healthy(), [Live])
            .AddCheck("database", new DatabaseHealthCheck(database), tags: [Ready]);
        return builder;
    }

    /// <summary>Maps both probes, open to callers without a token: the cluster's kubelet has none.</summary>
    public static TEndpoints MapSentraHealthEndpoints<TEndpoints>(this TEndpoints endpoints)
        where TEndpoints : IEndpointRouteBuilder
    {
        endpoints.MapHealthChecks(LivePath, Tagged(Live)).AllowAnonymous();
        endpoints.MapHealthChecks(ReadyPath, Tagged(Ready)).AllowAnonymous();
        return endpoints;
    }

    private static HealthCheckOptions Tagged(string tag) => new() { Predicate = check => check.Tags.Contains(tag) };
}
