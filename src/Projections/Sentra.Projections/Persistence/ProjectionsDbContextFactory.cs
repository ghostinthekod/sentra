using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Sentra.Projections.Persistence;

/// <summary>Lets the EF Core tools build the model to write migrations, without starting a host or a database.</summary>
internal sealed class ProjectionsDbContextFactory : IDesignTimeDbContextFactory<ProjectionsDbContext>
{
    public ProjectionsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ProjectionsDbContext>();
        ProjectionsDbContext.Configure(options, "Host=design-time-only");
        return new ProjectionsDbContext(options.Options, new TenantScope());
    }
}
