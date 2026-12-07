namespace Sentra.Analyst.Domain;

public enum EntityKind
{
    User,
    Device,
}

/// <summary>The user or device an escalated incident is about, or a held response action would change.</summary>
public sealed record Entity
{
    public const int MaxIdLength = 200;

    public Entity(EntityKind kind, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(id.Length, MaxIdLength);
        Kind = kind;
        Id = id;
    }

    public EntityKind Kind { get; }

    public string Id { get; }
}
