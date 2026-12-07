using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Sentra.Tests.Shared;

/// <summary>
/// Access tokens shaped as Entra ID issues them for the Sentra API (ADR 0024), signed with a key only the tests know.
/// An API under test trusts them through <see cref="Trust"/> and the <see cref="Settings"/>, and reaches no directory.
/// </summary>
internal static class TestTokens
{
    public const string Issuer = "https://login.sentra.test/tests/v2.0";
    public const string Audience = "api://sentra-tests";

    private static readonly SecurityKey Key = NewKey("sentra-tests");
    private static readonly SecurityKey SomeoneElsesKey = NewKey("someone-else");

    /// <summary>The configuration that turns sign-in on for the issuer and audience of these tokens.</summary>
    public static IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
    {
        ["Authentication:Authority"] = Issuer,
        ["Authentication:Audience"] = Audience,
    };

    /// <summary>Lets the API check these tokens without asking a directory for its keys.</summary>
    public static void Trust(JwtBearerOptions options)
    {
        var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
        configuration.SigningKeys.Add(Key);
        options.Configuration = configuration;
    }

    /// <summary>A token whose app roles let its holder work on these tenants.</summary>
    public static string ForTenants(params string[] tenantIds) => WithRoles([.. tenantIds.Select(tenant => $"tenant:{tenant}")]);

    public static string ForOperator() => WithRoles("operator");

    public static string WithRoles(params string[] roles) => Signed(Key, roles);

    /// <summary>A token of a person who signed in, named as Entra names a user in <c>preferred_username</c>, for these tenants.</summary>
    public static string ForAnalyst(string analyst, params string[] tenantIds) =>
        Signed(Key, [.. tenantIds.Select(tenant => $"tenant:{tenant}")], new() { ["preferred_username"] = analyst });

    /// <summary>A token like the others, but signed by a key the API does not trust.</summary>
    public static string SignedBySomeoneElse(params string[] tenantIds) =>
        Signed(SomeoneElsesKey, [.. tenantIds.Select(tenant => $"tenant:{tenant}")]);

    private static string Signed(SecurityKey key, string[] roles, Dictionary<string, object>? more = null) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Expires = DateTime.UtcNow.AddHours(1),
            Claims = new Dictionary<string, object>(more ?? []) { ["roles"] = roles, ["name"] = "Test analyst" },
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
        });

    private static RsaSecurityKey NewKey(string id) => new(RSA.Create(2048)) { KeyId = id };
}

/// <summary>
/// Adds a token to each request as the web app would for an analyst of the tenant in the route,
/// and an operator's token for routes outside any tenant.
/// </summary>
internal sealed class TenantOfTheRouteTokens : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization ??= new("Bearer", TokenFor(request.RequestUri!.AbsolutePath));
        return base.SendAsync(request, cancellationToken);
    }

    private static string TokenFor(string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments is ["tenants", var tenant, ..]
            ? TestTokens.ForTenants(Uri.UnescapeDataString(tenant))
            : TestTokens.ForOperator();
    }
}
