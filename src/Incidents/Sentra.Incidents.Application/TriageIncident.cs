namespace Sentra.Incidents.Application;

/// <summary>
/// A command this module sends to itself, delivered a settle delay later: triage the incident, which held
/// <paramref name="AlertCount"/> alerts when this was sent. If it still does, it has been quiet long enough.
/// </summary>
public sealed record TriageIncident(string TenantId, Guid IncidentId, int AlertCount);
