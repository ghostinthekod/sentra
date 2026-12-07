using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Persistence;

/// <summary>
/// Reads the simulated sign-in history. The triage agent, which lives as long as the worker, calls it in the
/// middle of a triage, so each question gets a database context of its own.
/// </summary>
internal sealed class SignInHistory(IServiceScopeFactory scopes) : ISignInHistory
{
    /// <summary>Enough to show what is usual for a user without filling the model's prompt.</summary>
    private const int Latest = 20;

    public async Task<IReadOnlyList<SignIn>> RecentAsync(TenantId tenantId, string userId, DateTimeOffset before, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IncidentsDbContext>();
        return await db.SignIns.AsNoTracking()
            .Where(signIn => signIn.TenantId == tenantId && signIn.UserId == userId && signIn.At < before)
            .OrderByDescending(signIn => signIn.At)
            .Take(Latest)
            .Select(signIn => new SignIn(signIn.At, signIn.Country, signIn.City))
            .ToListAsync(ct);
    }
}
