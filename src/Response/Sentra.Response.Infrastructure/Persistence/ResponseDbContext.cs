using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sentra.Response.Domain;
using Sentra.Response.Infrastructure.Execution;

namespace Sentra.Response.Infrastructure.Persistence;

internal sealed class ResponseDbContext(DbContextOptions<ResponseDbContext> options, TenantScope tenantScope) : DbContext(options)
{
    public const string Schema = "response";

    public DbSet<ResponseAction> Actions => Set<ResponseAction>();

    public DbSet<GuardrailPolicy> Policies => Set<GuardrailPolicy>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<SimulatedExecution> SimulatedExecutions => Set<SimulatedExecution>();

    private TenantId CurrentTenantId => tenantScope.TenantId;

    /// <summary>Points the provider at the database and keeps EF Core's migration history inside this module's schema.</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", Schema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<ResponseAction>(MapAction);
        modelBuilder.Entity<GuardrailPolicy>(MapPolicy);
        modelBuilder.Entity<AuditEntry>(MapAuditEntry);
        modelBuilder.Entity<SimulatedExecution>(MapSimulatedExecution);

        // The net under the tenant every repository query names itself: a query that forgets it still stays inside one tenant (ADR 0007).
        modelBuilder.Entity<ResponseAction>().HasQueryFilter(action => action.TenantId == CurrentTenantId);
        modelBuilder.Entity<GuardrailPolicy>().HasQueryFilter(policy => policy.TenantId == CurrentTenantId);
        modelBuilder.Entity<AuditEntry>().HasQueryFilter(entry => entry.TenantId == CurrentTenantId);
        modelBuilder.Entity<SimulatedExecution>().HasQueryFilter(execution => execution.TenantId == CurrentTenantId);
    }

    private static void MapAction(EntityTypeBuilder<ResponseAction> action)
    {
        action.ToTable("response_actions");
        action.HasKey(a => a.Id);
        action.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever()
            .HasConversion(id => id.Value, value => new ResponseActionId(value));
        action.Property(a => a.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        action.Property(a => a.IncidentId).HasColumnName("incident_id")
            .HasConversion(id => id.Value, value => new IncidentId(value));
        action.Property(a => a.Kind).HasColumnName("kind").HasMaxLength(20).HasConversion<string>();
        action.Property(a => a.Status).HasColumnName("status").HasMaxLength(20).HasConversion<string>();
        action.Property(a => a.RequestedAt).HasColumnName("requested_at");
        action.Property(a => a.ApprovalDeadline).HasColumnName("approval_deadline");

        // ADR 0015: a decision and a timeout can change one action at the same moment; the store refuses the second save.
        action.Property(a => a.Version).HasColumnName("version").IsConcurrencyToken();
        action.Property(a => a.ExecutionAttempts).HasColumnName("execution_attempts");
        action.Ignore(a => a.DomainEvents);
        action.OwnsOne(a => a.Target, target =>
        {
            target.Property(e => e.Kind).HasColumnName("target_kind").HasMaxLength(20).HasConversion<string>();
            target.Property(e => e.Id).HasColumnName("target_id").HasMaxLength(Entity.MaxIdLength);
        });
        action.Navigation(a => a.Target).IsRequired();
        action.OwnsOne(a => a.Decision, decision =>
        {
            decision.Property(d => d.Outcome).HasColumnName("decision_outcome").HasMaxLength(20).HasConversion<string>();
            decision.Property(d => d.Reason).HasColumnName("decision_reason");
        });
        action.Navigation(a => a.Decision).IsRequired();

        // An incident is answered once: the store refuses a second action whatever the handler believed.
        action.HasIndex(a => new { a.TenantId, a.IncidentId }).IsUnique().HasDatabaseName("ux_response_actions_tenant_id_incident_id");
    }

    private static void MapAuditEntry(EntityTypeBuilder<AuditEntry> entry)
    {
        entry.ToTable("audit_entries");

        // The store numbers the entries: the number is their order, also for two written at the same instant.
        entry.Property<long>("id").HasColumnName("id").UseIdentityAlwaysColumn();
        entry.HasKey("id");
        entry.Property(e => e.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        entry.Property(e => e.ActionId).HasColumnName("action_id")
            .HasConversion(id => id.Value, value => new ResponseActionId(value));
        entry.Property(e => e.Step).HasColumnName("step").HasMaxLength(40);
        entry.Property(e => e.Actor).HasColumnName("actor").HasMaxLength(AnalystId.MaxLength + 20);
        entry.Property(e => e.Detail).HasColumnName("detail");
        entry.Property(e => e.At).HasColumnName("at");
        entry.HasIndex(e => new { e.TenantId, e.ActionId }).HasDatabaseName("ix_audit_entries_tenant_id_action_id");
    }

    private static void MapSimulatedExecution(EntityTypeBuilder<SimulatedExecution> execution)
    {
        execution.ToTable("simulated_executions");

        // One row per action: the key is what lets the simulated executor be asked twice and act once.
        execution.HasKey(e => e.ActionId);
        execution.Property(e => e.ActionId).HasColumnName("action_id").ValueGeneratedNever();
        execution.Property(e => e.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        execution.Property(e => e.Kind).HasColumnName("kind").HasMaxLength(20).HasConversion<string>();
        execution.Property(e => e.TargetKind).HasColumnName("target_kind").HasMaxLength(20).HasConversion<string>();
        execution.Property(e => e.TargetId).HasColumnName("target_id").HasMaxLength(Entity.MaxIdLength);
        execution.Property(e => e.ExecutedAt).HasColumnName("executed_at");
    }

    private static void MapPolicy(EntityTypeBuilder<GuardrailPolicy> policy)
    {
        policy.ToTable("guardrail_policies");
        policy.HasKey(p => p.TenantId);
        policy.Property(p => p.TenantId).HasColumnName("tenant_id").HasMaxLength(TenantId.MaxLength)
            .HasConversion(tenantId => tenantId.Value, value => new TenantId(value));
        policy.Property(p => p.IsolateDevice).HasColumnName("isolate_device").HasMaxLength(20).HasConversion<string>();
        policy.Property(p => p.DisableUser).HasColumnName("disable_user").HasMaxLength(20).HasConversion<string>();
        policy.Property(p => p.ApprovalTimeLimit).HasColumnName("approval_time_limit")
            .HasDefaultValue(GuardrailPolicy.DefaultApprovalTimeLimit);

        policy.Ignore(p => p.ProtectedEntities);
        policy.Property<List<Entity>>("_protectedEntities").HasColumnName("protected_entities").HasColumnType("jsonb")
            .HasConversion(ProtectedEntitiesColumn.Converter, ProtectedEntitiesColumn.Comparer);
    }
}
