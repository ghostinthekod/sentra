using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace Sentra.Tests.AppHost;

/// <summary>
/// Ticket 28, ADR 0024: a local run has no Entra directory unless one is configured for the AppHost. Without one the hosts with an HTTP port (ADR 0026: the workers too) run
/// without sign-in; with one they check tokens from it and the web app signs in through it.
/// </summary>
public sealed class SignInSetupTests
{
    private const string Authority = "https://login.microsoftonline.com/00000000-0000-0000-0000-000000000001/v2.0";
    private const string Audience = "api://sentra";

    [Fact]
    public async Task Without_an_entra_directory_the_hosts_run_without_sign_in()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Sentra_AppHost>(ct);

        foreach (var api in new[] { "analyst", "ingestion", "pipeline", "response" })
        {
            var environment = await EnvironmentOfAsync(builder, api);
            Assert.Equal("false", environment["Authentication__Enabled"]);
            Assert.False(environment.ContainsKey("Authentication__Authority"));
        }

        Assert.False((await EnvironmentOfAsync(builder, "web")).ContainsKey("VITE_ENTRA_CLIENT_ID"));
    }

    [Fact]
    public async Task With_an_entra_directory_the_hosts_check_its_tokens_and_the_web_app_signs_in_through_it()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Sentra_AppHost>(
            [
                $"--SignIn:Authority={Authority}",
                $"--SignIn:Audience={Audience}",
                "--SignIn:WebClientId=web-app-client-id",
                "--SignIn:Scope=api://sentra/access",
            ],
            ct);

        foreach (var api in new[] { "analyst", "ingestion", "pipeline", "response" })
        {
            var environment = await EnvironmentOfAsync(builder, api);
            Assert.False(environment.ContainsKey("Authentication__Enabled"));
            Assert.Equal(Authority, environment["Authentication__Authority"]);
            Assert.Equal(Audience, environment["Authentication__Audience"]);
        }

        var web = await EnvironmentOfAsync(builder, "web");
        Assert.Equal("web-app-client-id", web["VITE_ENTRA_CLIENT_ID"]);
        Assert.Equal(Authority, web["VITE_ENTRA_AUTHORITY"]);
        Assert.Equal("api://sentra/access", web["VITE_ENTRA_SCOPE"]);
    }

    // Read as for publishing: the settings under test are plain text, and nothing has to be started to resolve them.
    private static async Task<Dictionary<string, string>> EnvironmentOfAsync(IDistributedApplicationTestingBuilder builder, string name)
    {
        var resource = builder.Resources.Single(resource => resource.Name == name);
        var context = new EnvironmentCallbackContext(
            new DistributedApplicationExecutionContext(DistributedApplicationOperation.Publish), resource, [], TestContext.Current.CancellationToken);
        foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await callback.Callback(context);
        }

        return context.EnvironmentVariables
            .Where(variable => variable.Value is string)
            .ToDictionary(variable => variable.Key, variable => (string)variable.Value);
    }
}
