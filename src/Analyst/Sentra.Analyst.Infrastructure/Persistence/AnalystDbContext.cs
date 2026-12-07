using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Infrastructure.Persistence;

internal sealed class AnalystDbContext(DbContextOptions<AnalystDbContext> options, TenantScope tenantScope) : DbContext(options)
{
    public const string Schema = "analyst";

    public DbSet<Escalation> Escalations => Set<Escalation>();

    public DbSet<HeldResponseAction> HeldActions => Set<HeldResponseAction>();

    public DbSet<Incident> Incidents => Set<Incident>();

    private TenantId CurrentTenantId => tenantScope.TenantId;

    /// <summary>Points the provider at the database and keeps EF Core's migration history inside this module's schema.</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<Escalation>(MapEscalation);
        modelBuilder.Entity<HeldResponseAction>(MapHeldAction);
        modelBuilder.Entity<Incident>(MapIncident);

        // The net under the tenant every repository query names itself: a query that forgets it still stays inside one tenant (ADR 0007).
        modelBuilder.Entity<Escalation>().HasQueryFilter(escalation => escalation.TenantId == CurrentTenantId);
        modelBuilder.Entity<HeldResponseAction>().HasQueryFilter(held => held.TenantId == CurrentTenantId);
        modelBuilder.Entity<Incident>().HasQueryFilter(incident => incident.TenantId == CurrentTenantId);
    }

    private static void MapEscalation(EntityTypeBuilder<Escalation> escalation)
    {
        escalation.ToTable("escalations");
        escalation.HasKey(e => e.Id);
        escalation.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever()
            .HasConversion(id => id.Value, value => new EscalationId(value));
        escalation.Property(e => e.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        escalation.Property(e => e.IncidentId).HasColumnName("incident_id")
            .HasConversion(id => id.Value, value => new IncidentId(value));
        escalation.Property(e => e.Confidence).HasColumnName("confidence");
        escalation.Property(e => e.Reasons).HasColumnName("reasons").HasField("_reasons");
        escalation.Property(e => e.EscalatedAt).HasColumnName("escalated_at");
        escalation.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).HasConversion<string>();
        escalation.Property(e => e.ClaimedBy).HasColumnName("claimed_by").HasMaxLength(AnalystId.MaxLength)
            .HasConversion(analyst => analyst!.Value.Value, value => new AnalystId(value));
        escalation.Property(e => e.ClaimedAt).HasColumnName("claimed_at");
        escalation.Property(e => e.Outcome).HasColumnName("outcome").HasMaxLength(20).HasConversion<string>();
        escalation.Property(e => e.ClosedAt).HasColumnName("closed_at");
        escalation.Property(e => e.Version).HasColumnName("version").IsConcurrencyToken();
        escalation.Ignore(e => e.DomainEvents);
        escalation.OwnsOne(e => e.Entity, MapEntity);
        escalation.Navigation(e => e.Entity).IsRequired();

        // An incident is escalated once: the store refuses a second escalation whatever the handler believed.
        escalation.HasIndex(e => new { e.TenantId, e.IncidentId }).IsUnique().HasDatabaseName("ux_escalations_tenant_id_incident_id");

        // The one list this table serves: a tenant's escalations, newest first.
        escalation.HasIndex(e => new { e.TenantId, e.EscalatedAt }).HasDatabaseName("ix_escalations_tenant_id_escalated_at");
    }

    private static void MapHeldAction(EntityTypeBuilder<HeldResponseAction> held)
    {
        held.ToTable("held_response_actions");
        held.HasKey(h => h.Id);
        held.Property(h => h.Id).HasColumnName("id").ValueGeneratedNever()
            .HasConversion(id => id.Value, value => new ResponseActionId(value));
        held.Property(h => h.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        held.Property(h => h.IncidentId).HasColumnName("incident_id")
            .HasConversion(id => id.Value, value => new IncidentId(value));
        held.Property(h => h.Kind).HasColumnName("kind").HasMaxLength(20).HasConversion<string>();
        held.Property(h => h.Reason).HasColumnName("reason");
        held.Property(h => h.HeldAt).HasColumnName("held_at");
        held.Property(h => h.ApprovalDeadline).HasColumnName("approval_deadline");
        held.Ignore(h => h.Status);
        held.Property(h => h.Decision).HasColumnName("decision").HasMaxLength(20).HasConversion<string>();
        held.Property(h => h.DecidedBy).HasColumnName("decided_by").HasMaxLength(AnalystId.MaxLength)
            .HasConversion(analyst => analyst!.Value.Value, value => new AnalystId(value));
        held.Property(h => h.DecidedAt).HasColumnName("decided_at");
        held.Property(h => h.ExpiredAt).HasColumnName("expired_at");
        held.Property(h => h.Version).HasColumnName("version").IsConcurrencyToken();
        held.Ignore(h => h.DomainEvents);
        held.OwnsOne(h => h.Target, target =>
        {
            target.Property(e => e.Kind).HasColumnName("target_kind").HasMaxLength(20).HasConversion<string>();
            target.Property(e => e.Id).HasColumnName("target_id").HasMaxLength(Entity.MaxIdLength);
        });
        held.Navigation(h => h.Target).IsRequired();

        // The one list this table serves: a tenant's held actions, the longest-waiting first.
        held.HasIndex(h => new { h.TenantId, h.HeldAt }).HasDatabaseName("ix_held_response_actions_tenant_id_held_at");
    }

    private static void MapIncident(EntityTypeBuilder<Incident> incident)
    {
        incident.ToTable("incidents");
        incident.HasKey(i => i.Id);
        incident.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever()
            .HasConversion(id => id.Value, value => new IncidentId(value));
        incident.Property(i => i.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        incident.Property(i => i.OpenedAt).HasColumnName("opened_at");
        incident.Property(i => i.Verdict).HasColumnName("verdict").HasMaxLength(20).HasConversion<string>();
        incident.Property(i => i.Confidence).HasColumnName("confidence");
        incident.Property(i => i.AutoResolvedAt).HasColumnName("auto_resolved_at");
        incident.Property(i => i.ChangedAt).HasColumnName("changed_at");
        incident.OwnsOne(i => i.Entity, entity =>
        {
            entity.Property(e => e.Kind).HasColumnName("entity_kind").HasMaxLength(20).HasConversion<string>();
            entity.Property(e => e.Id).HasColumnName("entity_id").HasMaxLength(Entity.MaxIdLength);
        });
        incident.Navigation(i => i.Entity).IsRequired();
        incident.Property(i => i.DecidedBy).HasColumnName("decided_by").HasMaxLength(20).HasConversion<string>();
        incident.Property(i => i.TriagedAt).HasColumnName("triaged_at");
        incident.Property<List<string>>("_reasons").HasColumnName("reasons");

        // One JSON array on the incident's row keeps the order the lookups were made in. It is replaced as a whole.
        incident.OwnsMany(i => i.Trail, lookup =>
        {
            lookup.ToJson("trail");
            lookup.Property(l => l.Tool).HasJsonPropertyName("tool");
            lookup.Property(l => l.Input).HasJsonPropertyName("input");
            lookup.Property(l => l.Result).HasJsonPropertyName("result");
        });
        incident.OwnsMany(i => i.Alerts, MapAlert);

        // The property hands out the alerts in time order; what is stored is the list behind it.
        incident.Navigation(i => i.Alerts).HasField("_alerts").UsePropertyAccessMode(PropertyAccessMode.Field);

        // The one list this table serves: a tenant's incidents, newest first.
        incident.HasIndex(i => new { i.TenantId, i.OpenedAt }).HasDatabaseName("ix_incidents_tenant_id_opened_at");
    }

    private static void MapAlert(OwnedNavigationBuilder<Incident, IncidentAlert> alert)
    {
        const string incidentId = "IncidentId";
        alert.ToTable("incident_alerts");
        alert.WithOwner().HasForeignKey(incidentId);
        alert.Property<IncidentId>(incidentId).HasColumnName("incident_id");
        alert.HasKey(incidentId, nameof(IncidentAlert.AlertId));
        alert.Property(a => a.AlertId).HasColumnName("alert_id").ValueGeneratedNever();
        alert.Property(a => a.Title).HasColumnName("title").HasMaxLength(500);
        alert.Property(a => a.Severity).HasColumnName("severity").HasMaxLength(20);
        alert.Property(a => a.OccurredAt).HasColumnName("occurred_at");
    }

    private static void MapEntity(OwnedNavigationBuilder<Escalation, Entity> entity)
    {
        entity.Property(e => e.Kind).HasColumnName("entity_kind").HasMaxLength(20).HasConversion<string>();
        entity.Property(e => e.Id).HasColumnName("entity_id").HasMaxLength(Entity.MaxIdLength);
    }
}
