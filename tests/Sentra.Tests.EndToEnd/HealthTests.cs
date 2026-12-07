using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.EndToEnd;

/// <summary>
/// Ticket 31: what a cluster asks a host. Alive says the process should not be restarted; ready says it may take traffic,
/// which it may not while its database does not answer.
/// </summary>
public sealed class HealthTests
{
    [Fact]
    public async Task A_host_whose_database_does_not_answer_is_alive_but_not_ready()
    {
        var ct = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder(
        [
            "--urls=http://127.0.0.1:0",
            "--ConnectionStrings:sentra=Host=127.0.0.1;Port=1;Database=sentra;Username=sentra;Password=none;Timeout=2",
        ]);
        builder.AddSentraHealthChecks();
        await using var host = builder.Build();
        host.MapSentraHealthEndpoints();
        await host.StartAsync(ct);

        using var client = new HttpClient
        {
            BaseAddress = new Uri(host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()),
        };

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Health.LivePath, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync(Health.ReadyPath, ct)).StatusCode);
    }
}
