using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Sentra.ServiceDefaults;

/// <summary>Who may call a Sentra API: callers with an Entra ID access token for it (ADR 0024).</summary>
public sealed record SignInOptions : IValidatableObject
{
    public const string Section = "Authentication";

    /// <summary>On unless turned off explicitly, so that a deployment that forgets the setting is closed, not open.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>The token issuer, such as <c>https://login.microsoftonline.com/{directory id}/v2.0</c>.</summary>
    public string? Authority { get; init; }

    /// <summary>The Sentra API's app registration, as the tokens name it in <c>aud</c>.</summary>
    public string? Audience { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enabled && (string.IsNullOrWhiteSpace(Authority) || string.IsNullOrWhiteSpace(Audience)))
        {
            yield return new ValidationResult(
                $"Sign-in is on, so {Section}:{nameof(Authority)} and {Section}:{nameof(Audience)} are needed. Only a local run turns it off.",
                [nameof(Authority), nameof(Audience)]);
        }
    }
}

/// <summary>The policies a Sentra API puts on its routes.</summary>
public static class SentraPolicies
{
    /// <summary>Any caller with a valid token.</summary>
    public const string SignedIn = "sentra-signed-in";

    /// <summary>A caller whose roles name the tenant of the route, or the tenant given as the resource.</summary>
    public const string Tenant = "sentra-tenant";

    /// <summary>A caller who runs the system, for what belongs to no tenant, such as dead letters.</summary>
    public const string Operator = "sentra-operator";
}

/// <summary>The app roles of the Sentra API's registration that grant access (ADR 0024).</summary>
public static class SentraRoles
{
    public const string Operator = "operator";

    public static string OfTenant(string tenantId) => $"tenant:{tenantId}";
}

public static class SignIn
{
    // Entra ID puts the app roles in "roles"; the names are kept as Entra writes them, not mapped to .NET's long claim types.
    private const string RolesClaim = "roles";
    private const string NameClaim = "name";

    /// <summary>Checks the access token of every request, and adds the policies of <see cref="SentraPolicies"/>.</summary>
    public static IHostApplicationBuilder AddSentraSignIn(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<SignInOptions>().BindConfiguration(SignInOptions.Section).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddSingleton<IAuthorizationHandler, TenantRoleHandler>();
        var signIn = builder.Configuration.GetSection(SignInOptions.Section).Get<SignInOptions>() ?? new SignInOptions();
        if (!signIn.Enabled)
        {
            builder.Services.AddAuthorization(LetEveryoneIn);
            return builder;
        }

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(jwt => CheckTokens(jwt, signIn));
        builder.Services.AddAuthorization(AskForRoles);
        return builder;
    }

    private static void CheckTokens(JwtBearerOptions jwt, SignInOptions signIn)
    {
        jwt.Authority = signIn.Authority;
        jwt.Audience = signIn.Audience;
        jwt.MapInboundClaims = false;
        jwt.TokenValidationParameters.RoleClaimType = RolesClaim;
        jwt.TokenValidationParameters.NameClaimType = NameClaim;
        jwt.Events = new JwtBearerEvents { OnMessageReceived = ReadTheTokenOfAHubConnection };
    }

    // A browser cannot set a header on a WebSocket, so SignalR sends the token in the query string; only the hubs read it there.
    private static Task ReadTheTokenOfAHubConnection(MessageReceivedContext context)
    {
        if (context.HttpContext.Request.Path.StartsWithSegments("/hubs")
            && context.Request.Query["access_token"].ToString() is { Length: > 0 } token)
        {
            context.Token = token;
        }

        return Task.CompletedTask;
    }

    private static void AskForRoles(AuthorizationOptions authorization)
    {
        authorization.AddPolicy(SentraPolicies.SignedIn, policy => policy.RequireAuthenticatedUser());
        authorization.AddPolicy(SentraPolicies.Tenant, policy => policy.RequireAuthenticatedUser().AddRequirements(new TenantRoleRequirement()));
        authorization.AddPolicy(SentraPolicies.Operator, policy => policy.RequireAuthenticatedUser().RequireRole(SentraRoles.Operator));
    }

    // Local runs only (ADR 0024): every policy still exists, so routes and hubs are the same, and each lets everyone in.
    private static void LetEveryoneIn(AuthorizationOptions authorization)
    {
        foreach (var name in new[] { SentraPolicies.SignedIn, SentraPolicies.Tenant, SentraPolicies.Operator })
        {
            authorization.AddPolicy(name, policy => policy.RequireAssertion(_ => true));
        }
    }
}

/// <summary>The caller's roles name the tenant asked about.</summary>
internal sealed class TenantRoleRequirement : IAuthorizationRequirement;

/// <summary>
/// Finds the tenant asked about, in the route of a request or as the resource a hub gives, and succeeds when the caller's
/// roles name it.
/// </summary>
internal sealed class TenantRoleHandler : AuthorizationHandler<TenantRoleRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, TenantRoleRequirement requirement)
    {
        var tenantId = context.Resource switch
        {
            string tenant => tenant,
            HttpContext http => http.GetRouteValue("tenantId") as string,
            _ => null,
        };
        if (tenantId is not null && context.User.IsInRole(SentraRoles.OfTenant(tenantId)))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
