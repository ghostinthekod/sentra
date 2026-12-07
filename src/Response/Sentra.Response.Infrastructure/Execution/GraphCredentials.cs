using Azure.Core;
using Azure.Identity;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>The Azure.Identity credential for each way the worker signs in to Microsoft Graph.</summary>
internal static class GraphCredentials
{
    // DefaultAzureCredential was left out: on a developer machine it would quietly act as whoever is signed in there.
    public static TokenCredential For(GraphSignIn signIn) => signIn switch
    {
        GraphSignIn.AsApp app => new ClientSecretCredential(app.DirectoryId, app.ClientId, app.ClientSecret),
        GraphSignIn.AsUserAssignedIdentity identity => new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(identity.ClientId)),
        GraphSignIn.AsSystemAssignedIdentity => new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned),
        _ => throw new ArgumentOutOfRangeException(nameof(signIn), signIn, "No credential for this way of signing in to Graph."),
    };
}
