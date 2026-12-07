namespace Sentra.Incidents.Domain;

public sealed record IncidentOpened(
    IncidentId IncidentId,
    TenantId TenantId,
    Entity Entity,
    AlertId FirstAlertId,
    DateTimeOffset OpenedAt,
    DateTimeOffset WindowEndsAt) : IDomainEvent;
