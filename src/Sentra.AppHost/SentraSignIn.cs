using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Configuration;

namespace Sentra.AppHost;

/// <summary>
/// The Entra ID directory a local run signs in with (ADR 0024), from the AppHost's <c>SignIn</c> settings, such as its user
/// secrets. Without an authority there is no directory, and the APIs run without sign-in.
/// </summary>
internal sealed record SentraSignIn(string? Authority, string? Audience, string? WebClientId, string? Scope)
{
    public bool HasDirectory => !string.IsNullOrWhiteSpace(Authority);

    public static SentraSignIn From(IConfiguration configuration)
    {
        var section = configuration.GetSection("SignIn");
        return new SentraSignIn(section["Authority"], section["Audience"], section["WebClientId"], section["Scope"]);
    }
}

internal static class SentraSignInSetup
{
    /// <summary>Lets an API check tokens from the directory, or, with none, turns its sign-in off explicitly.</summary>
    public static IResourceBuilder<T> WithSignIn<T>(this IResourceBuilder<T> api, SentraSignIn signIn)
        where T : IResourceWithEnvironment =>
        signIn.HasDirectory
            ? api.WithEnvironment("Authentication__Authority", signIn.Authority)
                .WithEnvironment("Authentication__Audience", signIn.Audience)
            : api.WithEnvironment("Authentication__Enabled", "false");

    /// <summary>Lets the web app sign analysts in through the directory; with none, it runs without sign-in.</summary>
    public static IResourceBuilder<T> WithWebSignIn<T>(this IResourceBuilder<T> web, SentraSignIn signIn)
        where T : IResourceWithEnvironment =>
        signIn.HasDirectory
            ? web.WithEnvironment("VITE_ENTRA_CLIENT_ID", signIn.WebClientId)
                .WithEnvironment("VITE_ENTRA_AUTHORITY", signIn.Authority)
                .WithEnvironment("VITE_ENTRA_SCOPE", signIn.Scope)
            : web;
}
