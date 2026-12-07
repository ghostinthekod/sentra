namespace Sentra.Incidents.Domain;

/// <summary>A benign verdict closed the incident without a human.</summary>
public sealed record IncidentAutoResolved(IncidentId IncidentId, TenantId TenantId, Entity Entity, DateTimeOffset ResolvedAt) : IDomainEvent;
