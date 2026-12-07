using Microsoft.Extensions.DependencyInjection;
using Sentra.Analyst.Application;
using Sentra.Analyst.Infrastructure.Messaging;
using Sentra.Analyst.Infrastructure.Persistence;
using Wolverine.EntityFrameworkCore;

namespace Sentra.Analyst.Infrastructure;

public static class AnalystInfrastructure
{
    public static IServiceCollection AddAnalystInfrastructure(this IServiceCollection services, string database)
    {
        services.AddDbContextWithWolverineIntegration<AnalystDbContext>(db => AnalystDbContext.Configure(db, database));
        services.AddScoped<TenantScope>();
        services.AddScoped<ITenantScope>(provider => provider.GetRequiredService<TenantScope>());
        services.AddScoped<IEscalationRepository, EscalationRepository>();
        services.AddScoped<IAnalystUnitOfWork, AnalystUnitOfWork>();
        services.AddScoped<IOpenEscalations, OpenEscalations>();
        services.AddScoped<IHeldResponseActionRepository, HeldResponseActionRepository>();
        services.AddScoped<IActionsAwaitingApproval, ActionsAwaitingApproval>();
        services.AddScoped<IIncidentRepository, IncidentRepository>();
        services.AddScoped<IIncidentList, IncidentList>();
        services.AddScoped<IIncidentDetail, IncidentDetailReader>();
        return services;
    }
}
