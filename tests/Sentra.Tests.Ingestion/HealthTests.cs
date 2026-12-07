using System.Net;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.Ingestion;

/// <summary>Ticket 31: the cluster asks the Ingestion API, without a token, whether it is alive and ready.</summary>
public sealed class HealthTests(IngestionApi api) : IClassFixture<IngestionApi>
{
    [Fact]
    public async Task The_ingestion_api_is_alive_and_ready_once_started()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cluster = api.AnonymousClient();

        Assert.Equal(HttpStatusCode.OK, (await cluster.GetAsync(Health.LivePath, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cluster.GetAsync(Health.ReadyPath, ct)).StatusCode);
    }
}
