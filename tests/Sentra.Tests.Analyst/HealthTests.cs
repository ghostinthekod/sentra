using System.Net;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.Analyst;

/// <summary>Ticket 31: the cluster asks the Analyst API, without a token, whether it is alive and ready.</summary>
[Collection(AnalystApiTests.Name)]
public sealed class HealthTests(AnalystApi api)
{
    [Fact]
    public async Task The_analyst_api_is_alive_and_ready_once_started()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cluster = api.AnonymousClient();

        Assert.Equal(HttpStatusCode.OK, (await cluster.GetAsync(Health.LivePath, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cluster.GetAsync(Health.ReadyPath, ct)).StatusCode);
    }
}
