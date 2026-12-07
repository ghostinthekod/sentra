using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Persistence;

/// <summary>A row of the simulated sign-in history. Real sign-in logs would come from the tenant's identity provider (ADR 0004).</summary>
internal sealed class SignInRecord
{
    public required Guid Id { get; init; }

    public required TenantId TenantId { get; init; }

    public required string UserId { get; init; }

    public required DateTimeOffset At { get; init; }

    public required string Country { get; init; }

    public required string City { get; init; }
}
