using System.Net;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.Projections;

/// <summary>Ticket 31: the cluster asks the Projection Worker, without a token, whether it is alive and ready.</summary>
[Collection(ProjectionWorkerTests.Name)]
public sealed class HealthTests(ProjectionWorkerFixture worker)
{
    [Fact]
    public async Task The_projection_worker_is_alive_and_ready_once_started()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cluster = worker.ClusterClient();

        Assert.Equal(HttpStatusCode.OK, (await cluster.GetAsync(Health.LivePath, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cluster.GetAsync(Health.ReadyPath, ct)).StatusCode);
    }
}
