namespace Sentra.Analyst.Domain;

public sealed record EscalationClosed(
    EscalationId EscalationId, TenantId TenantId, IncidentId IncidentId, Entity Entity, EscalationOutcome Outcome, AnalystId ClosedBy,
    DateTimeOffset ClosedAt) : IDomainEvent;
