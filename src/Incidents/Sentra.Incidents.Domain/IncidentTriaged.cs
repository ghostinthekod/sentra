namespace Sentra.Incidents.Domain;

public sealed record IncidentTriaged(
    IncidentId IncidentId, TenantId TenantId, Entity Entity, Verdict Verdict, DateTimeOffset TriagedAt) : IDomainEvent;
