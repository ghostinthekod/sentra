namespace Sentra.Response.Domain;

/// <summary>Identifies the human analyst who decided on a response action held for approval.</summary>
public readonly record struct AnalystId
{
    public const int MaxLength = 200;

    public AnalystId(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength)
        {
            throw new ArgumentException($"An analyst id is not blank and has at most {MaxLength} characters.", nameof(value));
        }

        Value = value;
    }

    public string Value { get; }

    public override string ToString() => Value;
}
