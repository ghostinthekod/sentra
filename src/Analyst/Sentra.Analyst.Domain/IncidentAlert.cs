namespace Sentra.Analyst.Domain;

/// <summary>An alert of an incident, as the incident's detail shows it.</summary>
public sealed record IncidentAlert(Guid AlertId, string Title, string Severity, DateTimeOffset OccurredAt);
