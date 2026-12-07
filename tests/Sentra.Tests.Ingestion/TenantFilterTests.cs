using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Contracts;
using Sentra.Ingestion.Persistence;

namespace Sentra.Tests.Ingestion;

public sealed class TenantFilterTests(IngestionApi api) : IClassFixture<IngestionApi>
{
    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_alerts()
    {
        var ct = TestContext.Current.CancellationToken;
        using var mine = await api.Client.PostAsJsonAsync("/tenants/tenant-filter-a/alerts", Alert(), ct);
        using var theirs = await api.Client.PostAsJsonAsync("/tenants/tenant-filter-b/alerts", Alert(), ct);
        mine.EnsureSuccessStatusCode();
        theirs.EnsureSuccessStatusCode();

        var seen = await QueryAsAsync("tenant-filter-a", db => db.Alerts.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-filter-a", Assert.Single(seen).TenantId.Value);
    }

    [Fact]
    public async Task A_query_without_a_current_tenant_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => QueryAsAsync(tenantId: null, db => db.Alerts.AsNoTracking().ToListAsync(ct)));
    }

    /// <summary>Runs a query against the API's own store as it runs while the API answers this tenant, or none.</summary>
    private async Task<T> QueryAsAsync<T>(string? tenantId, Func<IngestionDbContext, Task<T>> query)
    {
        await using var scope = api.Services.CreateAsyncScope();
        if (tenantId is not null)
        {
            scope.ServiceProvider.GetRequiredService<TenantScope>().Enter(new TenantId(tenantId));
        }

        return await query(scope.ServiceProvider.GetRequiredService<IngestionDbContext>());
    }

    private static AlertBody Alert() =>
        new(Guid.NewGuid().ToString(), new EntityBody("user", "bob@contoso.example"), "Many failed sign-ins", "medium", IngestionApi.Now.AddMinutes(-3));

    private sealed record AlertBody(string SourceAlertId, EntityBody Entity, string Title, string Severity, DateTimeOffset OccurredAt);

    private sealed record EntityBody(string Kind, string Id);
}
