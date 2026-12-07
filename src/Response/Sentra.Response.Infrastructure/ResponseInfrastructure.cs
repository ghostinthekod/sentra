using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Response.Application;
using Sentra.Response.Infrastructure.Execution;
using Sentra.Response.Infrastructure.Persistence;
using Wolverine.EntityFrameworkCore;

namespace Sentra.Response.Infrastructure;

public static class ResponseInfrastructure
{
    public static IServiceCollection AddResponseInfrastructure(this IServiceCollection services, string database, IConfiguration configuration)
    {
        services.AddDbContextWithWolverineIntegration<ResponseDbContext>(db => ResponseDbContext.Configure(db, database));
        services.AddScoped<TenantScope>();
        services.AddScoped<ITenantScope>(provider => provider.GetRequiredService<TenantScope>());
        services.AddScoped<IResponseActionRepository, ResponseActionRepository>();
        services.AddScoped<IGuardrailPolicyRepository, GuardrailPolicyRepository>();
        services.AddScoped<IResponseUnitOfWork, ResponseUnitOfWork>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddResponseExecution(configuration, database);
        return services;
    }
}
