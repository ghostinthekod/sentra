using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sentra.ServiceDefaults;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Ingestion;

/// <summary>Ticket 28, ADR 0024: the Ingestion API takes alerts only from a caller who may post for the tenant in the route.</summary>
public sealed class SignInTests(IngestionApi api) : IClassFixture<IngestionApi>
{
    [Fact]
    public async Task An_alert_posted_without_a_token_is_refused_and_not_stored()
    {
        var ct = TestContext.Current.CancellationToken;

        using var response = await PostAsync("tenant-signin-none", token: null, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, await api.CountStoredAlertsAsync("tenant-signin-none", ct));
    }

    [Fact]
    public async Task An_alert_posted_for_a_tenant_the_token_does_not_name_is_refused_and_not_stored()
    {
        var ct = TestContext.Current.CancellationToken;

        using var response = await PostAsync("tenant-signin-theirs", TestTokens.ForTenants("tenant-signin-mine"), ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await api.CountStoredAlertsAsync("tenant-signin-theirs", ct));
    }

    [Fact]
    public async Task An_alert_posted_for_the_tenant_the_token_names_is_accepted()
    {
        var ct = TestContext.Current.CancellationToken;

        using var response = await PostAsync("tenant-signin-mine", TestTokens.ForTenants("tenant-signin-mine"), ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public void Every_route_of_a_tenant_asks_for_the_tenants_role()
    {
        var routes = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(route => route.RoutePattern.Parameters.Any(parameter => parameter.Name == "tenantId"))
            .ToList();

        Assert.NotEmpty(routes);
        Assert.All(routes, route => Assert.Contains(
            route.Metadata.GetOrderedMetadata<IAuthorizeData>(), data => data.Policy == SentraPolicies.Tenant));
    }

    private async Task<HttpResponseMessage> PostAsync(string tenantId, string? token, CancellationToken ct)
    {
        using var client = new HttpClient(api.CreateHandler()) { BaseAddress = api.Client.BaseAddress };
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var alert = new
        {
            sourceAlertId = Guid.NewGuid().ToString(),
            entity = new { kind = "user", id = "alice@contoso.example" },
            title = "Sign-in from a new country",
            severity = "medium",
            occurredAt = IngestionApi.Now.AddMinutes(-1),
        };
        return await client.PostAsJsonAsync($"/tenants/{tenantId}/alerts", alert, ct);
    }
}
