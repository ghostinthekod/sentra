namespace Sentra.Contracts;

/// <summary>Who decided the verdict an <see cref="IncidentTriaged"/> carries.</summary>
public static class TriageDeciders
{
    /// <summary>The triage agent decided.</summary>
    public const string Agent = "agent";

    /// <summary>The rules decided, in the place of an agent that could not.</summary>
    public const string Rules = "rules";
}
