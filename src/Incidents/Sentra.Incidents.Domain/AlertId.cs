namespace Sentra.Incidents.Domain;

/// <summary>The id Sentra gave an alert when it was received.</summary>
public readonly record struct AlertId(Guid Value)
{
    public override string ToString() => Value.ToString();
}
