namespace Sentra.Response.Infrastructure.Execution;

/// <summary>Who the worker is to Microsoft Graph, decided from its settings; a blank setting counts as not given.</summary>
internal abstract record GraphSignIn
{
    private GraphSignIn()
    {
    }

    /// <summary>The app registration with its secret: for a local run, the secret kept in user secrets.</summary>
    public sealed record AsApp(string DirectoryId, string ClientId, string ClientSecret) : GraphSignIn;

    /// <summary>A managed identity created apart from the worker and given to it.</summary>
    public sealed record AsUserAssignedIdentity(string ClientId) : GraphSignIn;

    /// <summary>The managed identity Azure gives the worker itself.</summary>
    public sealed record AsSystemAssignedIdentity : GraphSignIn;

    public static GraphSignIn From(GraphOptions graph) =>
        (Given(graph.DirectoryId), Given(graph.ClientId), Given(graph.ClientSecret)) switch
        {
            ({ } directory, { } client, { } secret) => new AsApp(directory, client, secret),
            (_, { } client, _) => new AsUserAssignedIdentity(client),
            _ => new AsSystemAssignedIdentity(),
        };

    // Configuration binds an empty value as "", so blank and missing mean the same.
    internal static string? Given(string? setting) => string.IsNullOrWhiteSpace(setting) ? null : setting;
}
