using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Sentra.Analyst.Domain;
using Sentra.ServiceDefaults;

namespace Sentra.Analyst.Host;

/// <summary>
/// A hub whose connections each watch one tenant at a time: a connection is in the group named after the tenant it watches,
/// and what the hub tells a tenant goes to that group.
/// </summary>
internal abstract class TenantHub(IAuthorizationService authorization) : Hub
{
    private const string WatchedTenant = "watched-tenant";

    /// <summary>Starts telling this connection of the tenant, and stops telling it of the tenant it watched before.</summary>
    public async Task WatchTenant(string tenantId)
    {
        if (!TenantId.IsValid(tenantId))
        {
            throw new HubException($"A tenant id is not blank and has at most {TenantId.MaxLength} characters.");
        }

        if (Context.User is not { } user || !(await authorization.AuthorizeAsync(user, tenantId, SentraPolicies.Tenant)).Succeeded)
        {
            throw new HubException("This sign-in does not grant access to that tenant.");
        }

        if (Context.Items[WatchedTenant] is string before)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, before, Context.ConnectionAborted);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, tenantId, Context.ConnectionAborted);
        Context.Items[WatchedTenant] = tenantId;
    }
}
