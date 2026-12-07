namespace Sentra.Response.Domain;

/// <summary>Identifies the customer organisation a response action belongs to (ADR 0009).</summary>
public readonly record struct TenantId
{
    public const int MaxLength = 100;

    public TenantId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value.Length, MaxLength);
        Value = value;
    }

    public string Value { get; }

    public override string ToString() => Value;
}
