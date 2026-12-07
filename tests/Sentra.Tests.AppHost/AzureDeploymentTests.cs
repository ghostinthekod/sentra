using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Azure.AppContainers;
using Aspire.Hosting.Testing;

namespace Sentra.Tests.AppHost;

/// <summary>
/// Ticket 30, ADR 0027: published for Azure, the AppHost describes Container Apps with Event Hubs as the Kafka endpoint,
/// PostgreSQL flexible server and Application Insights. Nothing is deployed: the tests read the app model azd would read.
/// </summary>
public sealed class AzureDeploymentTests
{
    private static readonly string[] Hosts = ["ingestion", "pipeline", "response", "projections", "analyst"];

    private static readonly string[] Publishing =
    [
        "--operation", "publish", "--publisher", "default",
        "--SignIn:Authority=https://login.microsoftonline.com/00000000-0000-0000-0000-000000000001/v2.0",
        "--SignIn:Audience=api://sentra",
    ];

    [Fact]
    public async Task Published_for_azure_the_hosts_run_on_container_apps_with_azure_postgres_event_hubs_and_application_insights()
    {
        await using var builder = await PublishingAsync(Publishing);

        Assert.True(builder.ExecutionContext.IsPublishMode);
        Assert.Single(builder.Resources.OfType<AzureContainerAppEnvironmentResource>());
        Assert.Single(builder.Resources.OfType<AzurePostgresFlexibleServerResource>());
        Assert.Single(builder.Resources.OfType<AzureEventHubsResource>());
        Assert.Single(builder.Resources.OfType<AzureApplicationInsightsResource>());
        Assert.Empty(builder.Resources.OfType<KafkaServerResource>());
    }

    [Fact]
    public async Task Each_host_signs_in_to_event_hubs_kafka_endpoint_and_reports_to_application_insights()
    {
        await using var builder = await PublishingAsync(Publishing);

        foreach (var host in Hosts)
        {
            var environment = await EnvironmentOfAsync(builder, host);
            Assert.Equal("EntraId", environment["Kafka__SignIn"]);
            Assert.EndsWith(":9093", environment["ConnectionStrings__kafka"], StringComparison.Ordinal);
            Assert.Contains("eventHubsHostName", environment["ConnectionStrings__kafka"], StringComparison.Ordinal);
            Assert.True(environment.ContainsKey("APPLICATIONINSIGHTS_CONNECTION_STRING"), $"{host} is not told where Application Insights is.");
            Assert.True(environment.ContainsKey("ConnectionStrings__sentra"), $"{host} is not told where the database is.");
        }
    }

    [Fact]
    public async Task Only_the_two_apis_are_reachable_from_outside()
    {
        await using var builder = await PublishingAsync(Publishing);

        var external = builder.Resources.OfType<IResourceWithEndpoints>()
            .Where(host => host.Annotations.OfType<EndpointAnnotation>().Any(endpoint => endpoint.IsExternal))
            .Select(host => host.Name);

        Assert.Equal(["analyst", "ingestion"], external.Order());
    }

    [Fact]
    public async Task The_local_grafana_stack_and_the_web_apps_dev_server_are_not_deployed()
    {
        await using var builder = await PublishingAsync(Publishing);

        var names = builder.Resources.Select(resource => resource.Name).ToHashSet();

        Assert.DoesNotContain("web", names);
        Assert.DoesNotContain(names, name => name.StartsWith("grafana", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Publishing_without_an_entra_directory_is_refused_so_no_api_goes_out_without_sign_in()
    {
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => PublishingAsync(["--operation", "publish", "--publisher", "default"]));

        Assert.Contains("SignIn", refused.ToString(), StringComparison.Ordinal);
    }

    private static async Task<IDistributedApplicationTestingBuilder> PublishingAsync(string[] args) =>
        await DistributedApplicationTestingBuilder.CreateAsync<Projects.Sentra_AppHost>(args, TestContext.Current.CancellationToken);

    // Read as for publishing: values are expressions that azd resolves against the provisioned resources.
    private static async Task<Dictionary<string, string>> EnvironmentOfAsync(IDistributedApplicationTestingBuilder builder, string name)
    {
        var resource = builder.Resources.Single(resource => resource.Name == name);
        var context = new EnvironmentCallbackContext(builder.ExecutionContext, resource, [], TestContext.Current.CancellationToken);
        foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await callback.Callback(context);
        }

        return context.EnvironmentVariables.ToDictionary(variable => variable.Key, variable => AsText(variable.Value));
    }

    private static string AsText(object value) => value switch
    {
        string text => text,
        IManifestExpressionProvider expression => expression.ValueExpression,
        _ => value.ToString() ?? string.Empty,
    };
}
