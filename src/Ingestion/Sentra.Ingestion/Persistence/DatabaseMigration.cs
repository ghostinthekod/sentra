using Microsoft.EntityFrameworkCore;

namespace Sentra.Ingestion.Persistence;

internal static class DatabaseMigration
{
    public static async Task MigrateIngestionDatabaseAsync(this WebApplication app, CancellationToken ct)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IngestionDbContext>();
        await db.Database.MigrateAsync(ct);
    }
}
