namespace Sentra.Response.Domain;

/// <summary>
/// One entry of the tenant's audit log: a step in the life of a response action, who or what did it, and when.
/// Written once and never changed.
/// </summary>
public sealed record AuditEntry(TenantId TenantId, ResponseActionId ActionId, string Step, string Actor, string Detail, DateTimeOffset At);
