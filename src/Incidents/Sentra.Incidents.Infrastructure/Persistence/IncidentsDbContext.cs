using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Persistence;

internal sealed class IncidentsDbContext(DbContextOptions<IncidentsDbContext> options, TenantScope tenantScope) : DbContext(options)
{
    public const string Schema = "incidents";

    public DbSet<Incident> Incidents => Set<Incident>();

    public DbSet<SignInRecord> SignIns => Set<SignInRecord>();

    private TenantId CurrentTenantId => tenantScope.TenantId;

    /// <summary>Points the provider at the database and keeps EF Core's migration history inside this module's schema.</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<Incident>(MapIncident);
        modelBuilder.Entity<SignInRecord>(MapSignIn);

        // The net under the tenant every repository query names itself: a query that forgets it still stays inside one tenant (ADR 0007).
        modelBuilder.Entity<Incident>().HasQueryFilter(incident => incident.TenantId == CurrentTenantId);
        modelBuilder.Entity<SignInRecord>().HasQueryFilter(signIn => signIn.TenantId == CurrentTenantId);
    }

    private static void MapIncident(EntityTypeBuilder<Incident> incident)
    {
        incident.ToTable("incidents");
        incident.HasKey(i => i.Id);
        incident.Ignore(i => i.DomainEvents);
        incident.Property(i => i.Id).HasColumnName("id").HasConversion(id => id.Value, value => new IncidentId(value));
        incident.Property(i => i.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        incident.Property(i => i.OpenedAt).HasColumnName("opened_at");
        incident.Property(i => i.WindowEndsAt).HasColumnName("window_ends_at");
        incident.Property(i => i.TriagedAlertCount).HasColumnName("triaged_alert_count");
        incident.Property(i => i.EscalatedAt).HasColumnName("escalated_at");
        incident.Property(i => i.ResponseRequestedAt).HasColumnName("response_requested_at");

        // Adding an alert writes no column of the incident row, so the row's own xmin would not notice it.
        incident.Property(i => i.Version).HasColumnName("version").IsConcurrencyToken();
        incident.Property(i => i.Status).HasColumnName("status").HasMaxLength(20).HasConversion<string>();
        incident.Property(i => i.DecidedBy).HasColumnName("decided_by").HasMaxLength(20).HasConversion<string>();
        incident.OwnsOne(i => i.Verdict, MapVerdict);
        incident.OwnsOne(i => i.Entity, MapEntity);
        incident.Navigation(i => i.Entity).IsRequired();
        incident.OwnsMany(i => i.Alerts, MapAlert);
        incident.OwnsMany(i => i.Trail, MapLookup);
    }

    private static void MapEntity(OwnedNavigationBuilder<Incident, Entity> entity)
    {
        entity.Property(e => e.Kind).HasColumnName("entity_kind").HasMaxLength(20).HasConversion<string>();
        entity.Property(e => e.Id).HasColumnName("entity_id").HasMaxLength(Entity.MaxIdLength);

        // Finding the latest incident of an entity is the one query the Pipeline Worker runs for every alert.
        entity.HasIndex(e => new { e.Kind, e.Id }).HasDatabaseName("ix_incidents_entity_kind_entity_id");
    }

    private static void MapVerdict(OwnedNavigationBuilder<Incident, Verdict> verdict)
    {
        verdict.Property(v => v.Kind).HasColumnName("verdict_kind").HasMaxLength(20).HasConversion<string>();
        verdict.Property(v => v.Confidence).HasColumnName("verdict_confidence");
        verdict.Property(v => v.Reasons).HasColumnName("verdict_reasons");
    }

    private static void MapSignIn(EntityTypeBuilder<SignInRecord> signIn)
    {
        signIn.ToTable("sign_ins");
        signIn.HasKey(s => s.Id);
        signIn.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        signIn.Property(s => s.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        signIn.Property(s => s.UserId).HasColumnName("user_id").HasMaxLength(Entity.MaxIdLength);
        signIn.Property(s => s.At).HasColumnName("at");
        signIn.Property(s => s.Country).HasColumnName("country").HasMaxLength(100);
        signIn.Property(s => s.City).HasColumnName("city").HasMaxLength(100);

        // The one question asked of this table: a tenant's user, latest first.
        signIn.HasIndex(s => new { s.TenantId, s.UserId, s.At }).HasDatabaseName("ix_sign_ins_tenant_id_user_id_at");
    }

    private static void MapLookup(OwnedNavigationBuilder<Incident, Lookup> lookup)
    {
        // One JSON array on the incident's row: an array keeps the order the lookups were made in, which rows of a table
        // loaded next to the alerts do not. The trail is replaced as a whole with each verdict, and never queried by lookup.
        lookup.ToJson("trail");
        lookup.Property(l => l.Tool).HasJsonPropertyName("tool");
        lookup.Property(l => l.Input).HasJsonPropertyName("input");
        lookup.Property(l => l.Result).HasJsonPropertyName("result");
    }

    private static void MapAlert(OwnedNavigationBuilder<Incident, IncidentAlert> alert)
    {
        const string incidentId = "IncidentId";
        alert.ToTable("incident_alerts");
        alert.WithOwner().HasForeignKey(incidentId);
        alert.Property<IncidentId>(incidentId).HasColumnName("incident_id");
        alert.HasKey(incidentId, nameof(IncidentAlert.AlertId));
        alert.Property(a => a.AlertId).HasColumnName("alert_id").ValueGeneratedNever()
            .HasConversion(id => id.Value, value => new AlertId(value));
        alert.Property(a => a.Title).HasColumnName("title").HasMaxLength(500);
        alert.Property(a => a.Severity).HasColumnName("severity").HasMaxLength(20).HasConversion<string>();
        alert.Property(a => a.OccurredAt).HasColumnName("occurred_at");
        alert.Property(a => a.ReceivedAt).HasColumnName("received_at");
    }
}
