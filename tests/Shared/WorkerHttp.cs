using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Sentra.Tests.Shared;

/// <summary>
/// The HTTP port of a worker host started by a test: where an operator reaches its dead letters (ADR 0026) and a cluster
/// sends its health probes (ticket 31).
/// </summary>
internal static class WorkerHttp
{
    /// <summary>Lets a worker listen on a free local port.</summary>
    public const string AnyFreePort = "--urls=http://127.0.0.1:0";

    /// <summary>A client for the worker, with this access token, or none.</summary>
    public static HttpClient ClientFor(IHost worker, string? accessToken)
    {
        var address = worker.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        var client = new HttpClient { BaseAddress = new Uri(address) };
        if (accessToken is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client;
    }
}
