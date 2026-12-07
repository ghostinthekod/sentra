using Aspire.Hosting.ApplicationModel;

namespace Sentra.AppHost;

/// <summary>A local run: PostgreSQL and Kafka in containers, and the local Grafana stack beside the Aspire dashboard (ADR 0008).</summary>
internal sealed class LocalBackbone(
    IResourceBuilder<IResourceWithConnectionString> database,
    IResourceBuilder<KafkaServerResource> kafka,
    IResourceBuilder<ContainerResource> grafana) : ISentraBackbone
{
    public static LocalBackbone Add(IDistributedApplicationBuilder builder)
    {
        var database = builder.AddPostgres("postgres").AddDatabase("sentra");
        var kafka = builder.AddKafka("kafka");

        // ADR 0008, ticket 27: a local Grafana stack with Sentra's dashboard and lag alert, loaded from files in the repository.
        return new LocalBackbone(database, kafka, builder.AddSentraGrafana(kafka));
    }

    public IResourceBuilder<THost> Wire<THost>(IResourceBuilder<THost> host)
        where THost : IResourceWithEnvironment, IResourceWithWaitSupport =>
        host.WithReference(database)
            .WithReference(kafka)
            .WaitFor(database)
            .WaitFor(kafka)
            .WithGrafana(grafana);

    // On the developer's machine every endpoint is reachable already.
    public IResourceBuilder<THost> OpenToCallers<THost>(IResourceBuilder<THost> api)
        where THost : IResourceWithEndpoints => api;
}
