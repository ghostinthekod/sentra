namespace Sentra.Incidents.Domain;

/// <summary>One lookup of the triage agent: the tool it called, what it asked, and what it was told. A verdict's trail is its lookups in order.</summary>
public sealed record Lookup
{
    public Lookup(string tool, string input, string result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tool);
        Tool = tool;
        Input = input;
        Result = result;
    }

    public string Tool { get; }

    public string Input { get; }

    public string Result { get; }
}
