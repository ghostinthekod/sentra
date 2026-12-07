using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning.EventHubs;

namespace Sentra.AppHost;

/// <summary>
/// Published for Azure (ADR 0027): the hosts run on Container Apps, with PostgreSQL flexible server, Event Hubs as the Kafka
/// endpoint signed in to as each host's managed identity, and Application Insights. <c>azd up</c> provisions it.
/// </summary>
internal sealed class AzureBackbone(
    IResourceBuilder<IResourceWithConnectionString> database,
    IResourceBuilder<AzureEventHubsResource> eventHubs,
    IResourceBuilder<AzureApplicationInsightsResource> insights) : ISentraBackbone
{
    // Event Hubs speaks Kafka on this port of the namespace's host name.
    private const string KafkaPort = "9093";

    public static AzureBackbone Add(IDistributedApplicationBuilder builder, SentraSignIn signIn)
    {
        // The APIs answer the internet in Azure; without a directory they would answer everyone.
        if (!signIn.HasDirectory)
        {
            throw new InvalidOperationException(
                "Publishing for Azure needs the AppHost's SignIn settings (ADR 0024): the APIs must not go out without sign-in.");
        }

        builder.AddAzureContainerAppEnvironment("environment");

        // Password sign-in: the hosts use a plain Npgsql connection string. The password is a secret parameter azd asks for.
        var database = builder.AddAzurePostgresFlexibleServer("postgres")
            .WithPasswordAuthentication(builder.AddParameter("postgres-user"), builder.AddParameter("postgres-password", secret: true))
            .AddDatabase("sentra");

        // Kafka needs the Standard tier at least.
        var eventHubs = builder.AddAzureEventHubs("kafka")
            .ConfigureInfrastructure(infrastructure =>
                infrastructure.GetProvisionableResources().OfType<EventHubsNamespace>().Single().Sku =
                    new EventHubsSku { Name = EventHubsSkuName.Standard });

        return new AzureBackbone(database, eventHubs, builder.AddAzureApplicationInsights("insights"));
    }

    public IResourceBuilder<THost> Wire<THost>(IResourceBuilder<THost> host)
        where THost : IResourceWithEnvironment, IResourceWithWaitSupport =>
        host.WithReference(database)
            .WithEnvironment("ConnectionStrings__kafka", ReferenceExpression.Create($"{eventHubs.Resource.HostName}:{KafkaPort}"))
            // KafkaSignIn.EntraId in Sentra.KafkaSignIn; the AppHost does not reference the hosts' Wolverine setup.
            .WithEnvironment("Kafka__SignIn", "EntraId")

            // Owner, not only sender and receiver: the hosts create their topics through Kafka's admin protocol.
            .WithRoleAssignments(eventHubs, EventHubsBuiltInRole.AzureEventHubsDataOwner)
            .WithReference(insights);

    public IResourceBuilder<THost> OpenToCallers<THost>(IResourceBuilder<THost> api)
        where THost : IResourceWithEndpoints => api.WithExternalHttpEndpoints();
}
