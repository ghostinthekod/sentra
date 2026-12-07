namespace Sentra.Incidents.Domain;

/// <summary>A malicious verdict asked for a response action on the incident's entity.</summary>
public sealed record ResponseActionRequested(IncidentId IncidentId, TenantId TenantId, Entity Entity, Verdict Verdict, DateTimeOffset RequestedAt)
    : IDomainEvent;
