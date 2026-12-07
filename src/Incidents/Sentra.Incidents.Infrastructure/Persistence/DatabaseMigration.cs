using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Sentra.Incidents.Infrastructure.Persistence;

public static class DatabaseMigration
{
    public static async Task MigrateIncidentsDatabaseAsync(this IHost host, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IncidentsDbContext>();
        await db.Database.MigrateAsync(ct);
    }
}
