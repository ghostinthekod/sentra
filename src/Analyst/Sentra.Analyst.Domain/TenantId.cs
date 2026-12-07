namespace Sentra.Analyst.Domain;

/// <summary>Identifies the customer organisation an escalation belongs to (ADR 0009).</summary>
public readonly record struct TenantId
{
    public const int MaxLength = 100;

    public TenantId(string value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentException($"A tenant id is not blank and has at most {MaxLength} characters.", nameof(value));
        }

        Value = value;
    }

    /// <summary>Whether the text can be a tenant id, for callers that answer a wrong one instead of throwing.</summary>
    public static bool IsValid(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= MaxLength;

    public string Value { get; }

    public override string ToString() => Value;
}
