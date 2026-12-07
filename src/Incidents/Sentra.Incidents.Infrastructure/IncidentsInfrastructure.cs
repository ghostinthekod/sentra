using Microsoft.Extensions.DependencyInjection;
using Sentra.Incidents.Application;
using Sentra.Incidents.Infrastructure.Persistence;
using Wolverine.EntityFrameworkCore;

namespace Sentra.Incidents.Infrastructure;

public static class IncidentsInfrastructure
{
    public static IServiceCollection AddIncidentsInfrastructure(this IServiceCollection services, string database)
    {
        services.AddDbContextWithWolverineIntegration<IncidentsDbContext>(db => IncidentsDbContext.Configure(db, database));
        services.AddScoped<TenantScope>();
        services.AddScoped<ITenantScope>(provider => provider.GetRequiredService<TenantScope>());
        services.AddScoped<IIncidentRepository, IncidentRepository>();
        services.AddScoped<IIncidentsUnitOfWork, IncidentsUnitOfWork>();
        services.AddSingleton<ISignInHistory, SignInHistory>();
        services.AddSingleton<IIncidentHistory, IncidentHistory>();
        return services;
    }
}
