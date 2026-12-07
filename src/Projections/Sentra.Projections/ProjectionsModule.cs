using Microsoft.Extensions.DependencyInjection;
using Sentra.Projections.Metrics;
using Sentra.Projections.Persistence;

namespace Sentra.Projections;

public static class ProjectionsModule
{
    /// <summary>The read model and its query, for the host that builds it and for the host that serves it.</summary>
    public static IServiceCollection AddProjections(this IServiceCollection services, string database)
    {
        services.AddDbContext<ProjectionsDbContext>(db => ProjectionsDbContext.Configure(db, database));
        services.AddScoped<TenantScope>();
        services.AddScoped<TenantMetricsQuery>();
        return services;
    }
}
