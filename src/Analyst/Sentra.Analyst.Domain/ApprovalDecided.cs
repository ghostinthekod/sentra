namespace Sentra.Analyst.Domain;

public sealed record ApprovalDecided(
    ResponseActionId ActionId, TenantId TenantId, Entity Target, ApprovalDecision Decision, AnalystId DecidedBy, DateTimeOffset DecidedAt)
    : IDomainEvent;
