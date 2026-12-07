using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Sentra.Analyst.Infrastructure.Persistence;

/// <summary>Lets the EF Core tools build the model to write migrations, without starting the host or a database.</summary>
internal sealed class AnalystDbContextFactory : IDesignTimeDbContextFactory<AnalystDbContext>
{
    public AnalystDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AnalystDbContext>();
        AnalystDbContext.Configure(options, "Host=design-time-only");
        return new AnalystDbContext(options.Options, new TenantScope());
    }
}
