using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Sentra.Analyst.Infrastructure.Persistence;

public static class DatabaseMigration
{
    public static async Task MigrateAnalystDatabaseAsync(this IHost host, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AnalystDbContext>();
        await db.Database.MigrateAsync(ct);
    }
}
