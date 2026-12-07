using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>An open escalation as an analyst reads it in the list.</summary>
public sealed record OpenEscalation(
    Guid Id, Guid IncidentId, EntityKind EntityKind, string EntityId, double Confidence, IReadOnlyList<string> Reasons, DateTimeOffset EscalatedAt,
    string? ClaimedBy);

/// <summary>The escalations of a tenant that wait for an outcome, claimed or not.</summary>
public interface IOpenEscalations
{
    /// <summary>The tenant's open escalations, newest first. Only those of the tenant.</summary>
    Task<IReadOnlyList<OpenEscalation>> OfTenantAsync(TenantId tenantId, CancellationToken ct);
}
