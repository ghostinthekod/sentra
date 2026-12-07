namespace Sentra.Incidents.Domain;

/// <summary>An alert as an incident keeps it.</summary>
public sealed record IncidentAlert(AlertId AlertId, string Title, Severity Severity, DateTimeOffset OccurredAt, DateTimeOffset ReceivedAt);
