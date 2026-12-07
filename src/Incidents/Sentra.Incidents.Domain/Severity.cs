namespace Sentra.Incidents.Domain;

/// <summary>How serious the tenant's alert source rated an alert. Ordered from least to most severe.</summary>
public enum Severity
{
    Low,
    Medium,
    High,
    Critical,
}
