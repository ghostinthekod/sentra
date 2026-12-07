using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>A benign verdict closed an incident without a human. Published on <see cref="Topics.Incidents"/>.</summary>
[MessageIdentity("sentra.incident-auto-resolved")]
public sealed record IncidentAutoResolved(
    TenantId TenantId,
    Guid IncidentId,
    string EntityKind,
    string EntityId,
    DateTimeOffset ResolvedAt);
