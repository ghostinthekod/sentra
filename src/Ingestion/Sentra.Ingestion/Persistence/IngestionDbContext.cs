using Microsoft.EntityFrameworkCore;
using Sentra.Contracts;
using Sentra.Ingestion.Alerts;

namespace Sentra.Ingestion.Persistence;

internal sealed class IngestionDbContext(DbContextOptions<IngestionDbContext> options, TenantScope tenantScope) : DbContext(options)
{
    public const string Schema = "ingestion";

    public const string OneAlertPerSourceIdIndex = "ux_alerts_tenant_id_source_alert_id";

    public DbSet<Alert> Alerts => Set<Alert>();

    private TenantId CurrentTenantId => tenantScope.TenantId;

    /// <summary>Points the provider at the database and keeps EF Core's migration history inside this module's schema.</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<Alert>(alert =>
        {
            alert.ToTable("alerts");
            alert.HasKey(a => a.Id);

            // The net under the tenant every repository query names itself: a query that forgets it still stays inside one tenant (ADR 0007).
            alert.HasQueryFilter(a => a.TenantId == CurrentTenantId);

            // Two requests with the same alert can pass the "already known" check together; the database decides.
            alert.HasIndex(a => new { a.TenantId, a.SourceAlertId }).IsUnique().HasDatabaseName(OneAlertPerSourceIdIndex);
            alert.Property(a => a.Id).HasColumnName("id");
            alert.Property(a => a.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
                .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
            alert.Property(a => a.SourceAlertId).HasColumnName("source_alert_id").HasMaxLength(200);
            alert.Property(a => a.EntityKind).HasColumnName("entity_kind").HasMaxLength(20);
            alert.Property(a => a.EntityId).HasColumnName("entity_id").HasMaxLength(200);
            alert.Property(a => a.Title).HasColumnName("title").HasMaxLength(500);
            alert.Property(a => a.Severity).HasColumnName("severity").HasMaxLength(20);
            alert.Property(a => a.OccurredAt).HasColumnName("occurred_at");
            alert.Property(a => a.ReceivedAt).HasColumnName("received_at");
        });
    }
}
