namespace Sentra.Analyst.Domain;

public readonly record struct EscalationId(Guid Value)
{
    public static EscalationId New() => new(Guid.CreateVersion7());
}

/// <summary>The incident an escalation is about. The incident itself lives in the Incidents module.</summary>
public readonly record struct IncidentId(Guid Value);

/// <summary>The response action a held action mirrors. The action itself lives in the Response module.</summary>
public readonly record struct ResponseActionId(Guid Value);
