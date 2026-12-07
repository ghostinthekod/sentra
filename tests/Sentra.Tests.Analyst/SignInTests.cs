using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Sentra.ServiceDefaults;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Analyst;

/// <summary>Ticket 28, ADR 0024: the Analyst API answers only a valid token, and only for the tenants its roles name.</summary>
[Collection(AnalystApiTests.Name)]
public sealed class SignInTests(AnalystApi api)
{
    [Fact]
    public async Task A_request_without_a_token_is_refused()
    {
        using var response = await GetAsync("/tenants/tenant-signin/escalations", token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_token_signed_by_someone_the_api_does_not_trust_is_refused()
    {
        using var response = await GetAsync("/tenants/tenant-signin/escalations", TestTokens.SignedBySomeoneElse("tenant-signin"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_request_for_another_tenants_data_is_refused()
    {
        using var response = await GetAsync("/tenants/tenant-theirs/incidents", TestTokens.ForTenants("tenant-mine"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_request_for_a_tenant_the_token_names_is_answered()
    {
        using var response = await GetAsync("/tenants/tenant-mine/incidents", TestTokens.ForTenants("tenant-other", "tenant-mine"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Dead_letters_are_refused_to_an_analyst_who_is_not_an_operator()
    {
        using var response = await GetAsync("/dead-letters", TestTokens.ForTenants("tenant-mine"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Watching_the_incidents_of_another_tenant_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchAsync("tenant-hub-mine", ct);

        await Assert.ThrowsAsync<HubException>(() => watcher.WatchTenantAsync("tenant-hub-theirs", ct));
    }

    [Fact]
    public async Task A_hub_connection_without_a_token_is_refused()
    {
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Client.BaseAddress!, "/hubs/incidents"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => api.CreateHandler();
            })
            .Build();

        var refused = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    public async Task A_browser_connects_to_a_hub_with_its_token_in_the_address(bool withToken, HttpStatusCode expected)
    {
        // A browser's WebSocket cannot carry a header, so SignalR puts the token in the query string.
        var token = withToken ? $"&access_token={TestTokens.ForTenants("tenant-hub-mine")}" : "";
        using var client = new HttpClient(api.CreateHandler()) { BaseAddress = api.Client.BaseAddress };

        using var response = await client.PostAsync(
            new Uri($"/hubs/incidents/negotiate?negotiateVersion=1{token}", UriKind.Relative), null, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task A_token_in_the_address_is_not_read_outside_the_hubs()
    {
        using var response = await GetAsync($"/tenants/tenant-mine/incidents?access_token={TestTokens.ForTenants("tenant-mine")}", token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Every_route_of_a_tenant_asks_for_the_tenants_role()
    {
        var routes = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(route => route.RoutePattern.Parameters.Any(parameter => parameter.Name == "tenantId"))
            .ToList();

        Assert.NotEmpty(routes);
        Assert.All(routes, route => Assert.Contains(
            route.Metadata.GetOrderedMetadata<IAuthorizeData>(), data => data.Policy == SentraPolicies.Tenant));
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string? token)
    {
        using var client = new HttpClient(api.CreateHandler()) { BaseAddress = api.Client.BaseAddress };
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
    }
}
