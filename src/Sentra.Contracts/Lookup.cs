namespace Sentra.Contracts;

/// <summary>One lookup of the triage agent: the tool it called, what it asked, and what it was told. A verdict's trail is its lookups in order.</summary>
public sealed record Lookup(string Tool, string Input, string Result);
