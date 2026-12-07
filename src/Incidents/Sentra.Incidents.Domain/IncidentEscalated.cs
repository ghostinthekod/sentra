namespace Sentra.Incidents.Domain;

/// <summary>A suspicious verdict handed the incident to a human analyst.</summary>
public sealed record IncidentEscalated(IncidentId IncidentId, TenantId TenantId, Entity Entity, Verdict Verdict, DateTimeOffset EscalatedAt)
    : IDomainEvent;
