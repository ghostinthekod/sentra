using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>The words the API uses for an incident's entity kind, state and verdict.</summary>
internal static class IncidentText
{
    public static string Of(EntityKind kind) => kind switch
    {
        EntityKind.User => "user",
        EntityKind.Device => "device",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "An entity kind without a word in the API."),
    };

    public static string Of(IncidentState state) => state switch
    {
        IncidentState.Open => "open",
        IncidentState.AutoResolved => "auto-resolved",
        IncidentState.Escalated => "escalated",
        IncidentState.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "An incident state without a word in the API."),
    };

    public static string? Of(Verdict? verdict) => verdict switch
    {
        null => null,
        Verdict.Benign => "benign",
        Verdict.Suspicious => "suspicious",
        Verdict.Malicious => "malicious",
        _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, "A verdict without a word in the API."),
    };

    public static string? Of(TriageDecider? decidedBy) => decidedBy switch
    {
        null => null,
        TriageDecider.Agent => "agent",
        TriageDecider.Rules => "rules",
        _ => throw new ArgumentOutOfRangeException(nameof(decidedBy), decidedBy, "A decider without a word in the API."),
    };
}
