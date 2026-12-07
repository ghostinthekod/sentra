using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;

namespace Sentra.Spikes.Wolverine;

public sealed record SpikeEvent(Guid RowId);

[MessageIdentity("sentra.spike-named")]
public sealed record SpikeNamedEvent(Guid RowId);

public sealed class SpikeRow
{
    public Guid Id { get; init; }
}

public sealed class SpikeDbContext(DbContextOptions<SpikeDbContext> options) : DbContext(options)
{
    public DbSet<SpikeRow> Rows => Set<SpikeRow>();

    public DbSet<HandledRow> Handled => Set<HandledRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SpikeRow>().ToTable("spike_rows").Property(row => row.Id).HasColumnName("id");
        modelBuilder.Entity<HandledRow>(handled =>
        {
            handled.ToTable("spike_handled").HasKey(row => row.Position);
            handled.Property(row => row.Position).HasColumnName("position").ValueGeneratedOnAdd();
            handled.Property(row => row.MessageId).HasColumnName("message_id");
            handled.Property(row => row.Node).HasColumnName("node");
            handled.Property(row => row.Key).HasColumnName("key");
            handled.Property(row => row.Sequence).HasColumnName("sequence");
        });
    }
}
