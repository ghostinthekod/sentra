using System.Security.Claims;
using Sentra.Analyst.Host;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.Analyst;

public sealed class SignedInAnalystTests
{
    private static readonly SignInOptions SignInOn = new() { Authority = "https://login.sentra.test/v2.0", Audience = "api://sentra" };
    private static readonly SignInOptions SignInOff = new() { Enabled = false };

    [Fact]
    public void The_analyst_is_the_user_the_token_names()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("preferred_username", "alice@sentra.example")], "Bearer"));

        Assert.Equal("alice@sentra.example", SignedInAnalyst.Of(user, SignInOn)?.Value);
    }

    [Fact]
    public void A_token_that_names_no_user_names_no_analyst()
    {
        var application = new ClaimsPrincipal(new ClaimsIdentity([new Claim("roles", "tenant:contoso")], "Bearer"));

        Assert.Null(SignedInAnalyst.Of(application, SignInOn));
    }

    [Fact]
    public void Without_sign_in_every_caller_is_the_analyst_of_a_local_run()
    {
        // A local run has nobody signed in, and the API lets every caller in: the analyst is named as such, not left blank.
        Assert.Equal(SignedInAnalyst.OnALocalRun, SignedInAnalyst.Of(new ClaimsPrincipal(new ClaimsIdentity()), SignInOff));
    }
}
