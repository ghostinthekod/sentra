using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>The sign-ins a tenant's users made, for the triage agent to look up (ADR 0004).</summary>
public interface ISignInHistory
{
    /// <summary>The user's latest sign-ins before the moment, newest first. Only those of the tenant.</summary>
    Task<IReadOnlyList<SignIn>> RecentAsync(TenantId tenantId, string userId, DateTimeOffset before, CancellationToken ct);
}
