using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Sentra.Response.Infrastructure.Persistence;

public static class DatabaseMigration
{
    public static async Task MigrateResponseDatabaseAsync(this IHost host, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ResponseDbContext>();
        await db.Database.MigrateAsync(ct);
    }
}
