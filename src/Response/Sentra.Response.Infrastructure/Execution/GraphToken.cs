using System.Net.Http.Headers;
using Azure.Core;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>Adds a token for Microsoft Graph to each request, from the managed identity or the app registration's secret.</summary>
internal sealed class GraphToken(TokenCredential credential) : DelegatingHandler
{
    private static readonly TokenRequestContext ForGraph = new(["https://graph.microsoft.com/.default"]);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await credential.GetTokenAsync(ForGraph, cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return await base.SendAsync(request, cancellationToken);
    }
}
