namespace Sentra.Response.Domain;

public readonly record struct ResponseActionId(Guid Value)
{
    public static ResponseActionId New() => new(Guid.CreateVersion7());
}

/// <summary>The incident a response action answers. The incident itself lives in the Incidents module.</summary>
public readonly record struct IncidentId(Guid Value);
