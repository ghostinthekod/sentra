using Microsoft.EntityFrameworkCore;
using Sentra.Contracts;
using Sentra.Projections.Metrics;

namespace Sentra.Projections.Persistence;

public sealed class ProjectionsDbContext(DbContextOptions<ProjectionsDbContext> options, TenantScope tenantScope) : DbContext(options)
{
    public const string Schema = "projections";

    public DbSet<IncidentMetrics> IncidentMetrics => Set<IncidentMetrics>();

    private TenantId CurrentTenantId => tenantScope.TenantId;

    /// <summary>Points the provider at the database and keeps EF Core's migration history inside this module's schema.</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<IncidentMetrics>(metrics =>
        {
            metrics.ToTable("incident_metrics");
            metrics.HasKey(f => f.IncidentId);

            // The net under the tenant every query names itself: a query that forgets it still stays inside one tenant (ADR 0007).
            metrics.HasQueryFilter(f => f.TenantId == CurrentTenantId);
            metrics.HasIndex(f => f.TenantId);
            metrics.Property(f => f.IncidentId).HasColumnName("incident_id").ValueGeneratedNever();
            metrics.Property(f => f.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
                .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
            metrics.Property(f => f.OpenedAt).HasColumnName("opened_at");
            metrics.Property(f => f.Verdict).HasColumnName("verdict").HasMaxLength(20);
            metrics.Property(f => f.FirstVerdictAt).HasColumnName("first_verdict_at");
            metrics.Property(f => f.LatestVerdictAt).HasColumnName("latest_verdict_at");
            metrics.Ignore(f => f.TimeToVerdict);
        });
    }
}
