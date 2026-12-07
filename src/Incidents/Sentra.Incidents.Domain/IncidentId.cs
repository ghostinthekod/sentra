namespace Sentra.Incidents.Domain;

public readonly record struct IncidentId(Guid Value)
{
    // Version 7 ids sort by creation time, which keeps the primary key index compact.
    public static IncidentId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
