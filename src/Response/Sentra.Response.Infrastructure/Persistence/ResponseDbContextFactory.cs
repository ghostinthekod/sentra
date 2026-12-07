using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Sentra.Response.Infrastructure.Persistence;

/// <summary>Lets the EF Core tools build the model to write migrations, without starting the host or a database.</summary>
internal sealed class ResponseDbContextFactory : IDesignTimeDbContextFactory<ResponseDbContext>
{
    public ResponseDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ResponseDbContext>();
        ResponseDbContext.Configure(options, "Host=design-time-only");
        return new ResponseDbContext(options.Options, new TenantScope());
    }
}
