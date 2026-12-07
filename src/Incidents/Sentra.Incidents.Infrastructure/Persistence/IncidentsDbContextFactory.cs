using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Sentra.Incidents.Infrastructure.Persistence;

/// <summary>Lets the EF Core tools build the model to write migrations, without starting the host or a database.</summary>
internal sealed class IncidentsDbContextFactory : IDesignTimeDbContextFactory<IncidentsDbContext>
{
    public IncidentsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IncidentsDbContext>();
        IncidentsDbContext.Configure(options, "Host=design-time-only");
        return new IncidentsDbContext(options.Options, new TenantScope());
    }
}
