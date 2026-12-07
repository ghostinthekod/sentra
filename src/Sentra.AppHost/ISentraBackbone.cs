using Aspire.Hosting.ApplicationModel;

namespace Sentra.AppHost;

/// <summary>
/// What every host is wired to: the database, Kafka and the telemetry collectors. Containers for a local run, Azure
/// resources when the AppHost is published (ADR 0027); the hosts are described once, against either.
/// </summary>
internal interface ISentraBackbone
{
    /// <summary>Gives the host its database and Kafka connection and tells it where its telemetry goes.</summary>
    IResourceBuilder<THost> Wire<THost>(IResourceBuilder<THost> host)
        where THost : IResourceWithEnvironment, IResourceWithWaitSupport;

    /// <summary>Lets callers outside Sentra reach the host's HTTP endpoint: the two APIs.</summary>
    IResourceBuilder<THost> OpenToCallers<THost>(IResourceBuilder<THost> api)
        where THost : IResourceWithEndpoints;
}
