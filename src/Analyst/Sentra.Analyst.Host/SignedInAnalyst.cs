using System.Security.Claims;
using Sentra.Analyst.Domain;
using Sentra.ServiceDefaults;

namespace Sentra.Analyst.Host;

/// <summary>
/// The analyst who claims, closes or decides: the person who signed in, never a name the request gives, so that the
/// audit log records who really did it.
/// </summary>
internal static class SignedInAnalyst
{
    // Entra ID names a signed-in user here in a v2.0 access token; a token an application got for itself has no user.
    private const string UserClaim = "preferred_username";

    /// <summary>Who acts when nobody can sign in: a local run lets every caller in (ADR 0024).</summary>
    public static readonly AnalystId OnALocalRun = new("analyst on a local run");

    /// <summary>The analyst the caller is, or none when the token names no person.</summary>
    public static AnalystId? Of(ClaimsPrincipal user, SignInOptions signIn)
    {
        if (!signIn.Enabled)
        {
            return OnALocalRun;
        }

        return user.FindFirstValue(UserClaim) is { } name && AnalystId.IsValid(name) ? new AnalystId(name) : null;
    }
}
