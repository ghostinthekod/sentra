namespace Sentra.Response.Domain;

public enum EntityKind
{
    User,
    Device,
}

/// <summary>The user or device a response action targets.</summary>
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
