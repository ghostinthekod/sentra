using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Sentra.Projections.Persistence;

public static class DatabaseMigration
{
    /// <summary>
    /// Brings the <c>projections</c> schema up to date. Both hosts that use it call this at startup, so the Analyst API
    /// can answer before the Projection Worker first ran; EF Core's migration lock lets only one of them apply a migration.
    /// </summary>
    public static async Task MigrateProjectionsDatabaseAsync(this IHost host, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ProjectionsDbContext>();
        await db.Database.MigrateAsync(ct);
    }
}
