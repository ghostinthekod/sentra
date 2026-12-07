namespace Sentra.Incidents.Domain;

/// <summary>An alert joined an incident, the one that opened it included; the incident now holds <paramref name="AlertCount"/> alerts.</summary>
public sealed record AlertJoinedIncident(IncidentId IncidentId, TenantId TenantId, AlertId AlertId, int AlertCount) : IDomainEvent;
