using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace Sentra.Tests.AppHost;

/// <summary>Ticket 31: every host answers health probes, so the AppHost gives every host an HTTP endpoint.</summary>
public sealed class HostEndpointTests
{
    [Theory]
    [InlineData("ingestion")]
    [InlineData("pipeline")]
    [InlineData("response")]
    [InlineData("projections")]
    [InlineData("analyst")]
    public async Task Every_host_gets_an_http_endpoint(string host)
    {
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Sentra_AppHost>(
            TestContext.Current.CancellationToken);

        var resource = builder.Resources.Single(resource => resource.Name == host);

        Assert.Contains(resource.Annotations.OfType<EndpointAnnotation>(), endpoint => endpoint.UriScheme == "http");
    }
}
