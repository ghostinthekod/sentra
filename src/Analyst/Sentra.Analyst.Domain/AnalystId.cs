namespace Sentra.Analyst.Domain;

/// <summary>Identifies the human analyst who works on an escalation or decides on a held response action.</summary>
public readonly record struct AnalystId
{
    public const int MaxLength = 200;

    public AnalystId(string value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentException($"An analyst id is not blank and has at most {MaxLength} characters.", nameof(value));
        }

        Value = value;
    }

    public string Value { get; }

    /// <summary>Whether the text can be an analyst id, for callers that answer a wrong one instead of throwing.</summary>
    public static bool IsValid(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= MaxLength;

    public override string ToString() => Value;
}
