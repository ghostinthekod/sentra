using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Triage;

/// <summary>
/// The tool with which the agent looks up a user's recent sign-ins while judging one incident.
/// Made per incident, with the tenant fixed by our code: the model names a user, never a tenant (ADR 0004).
/// </summary>
internal sealed class SignInLookup(ISignInHistory signIns, Incident incident, LookupBudget budget)
{
    public const string ToolName = "GetRecentSignIns";

    public AIFunction AsTool() => AIFunctionFactory.Create(
        GetRecentSignInsAsync, ToolName,
        "Looks up where and when a user signed in recently, newest first. Read-only. Use it to tell whether a sign-in location is usual for the user.");

    private Task<string> GetRecentSignInsAsync(
        [Description("The id of the user, as it appears in the incident, for example bob@contoso.example.")] string userId,
        CancellationToken ct) =>
        budget.SpendAsync(ToolName, JsonSerializer.Serialize(new { userId }), lookingUp => LookUpAsync(userId, lookingUp), ct);

    private async Task<string> LookUpAsync(string userId, CancellationToken ct)
    {
        // Only what came before the story began is the user's habit: later sign-ins may be the attacker's.
        var found = await signIns.RecentAsync(incident.TenantId, userId, incident.FirstOccurrence, ct);
        return JsonSerializer.Serialize(found, JsonSerializerOptions.Web);
    }
}
