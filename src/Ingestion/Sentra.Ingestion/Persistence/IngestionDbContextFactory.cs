using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Sentra.Ingestion.Persistence;

/// <summary>Lets the EF Core tools build the model to write migrations, without starting the host or a database.</summary>
internal sealed class IngestionDbContextFactory : IDesignTimeDbContextFactory<IngestionDbContext>
{
    public IngestionDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IngestionDbContext>();
        IngestionDbContext.Configure(options, "Host=design-time-only");
        return new IngestionDbContext(options.Options, new TenantScope());
    }
}
