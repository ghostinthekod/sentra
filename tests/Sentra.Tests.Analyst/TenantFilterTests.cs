using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;
using Sentra.Analyst.Infrastructure.Persistence;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class TenantFilterTests(AnalystApi api)
{
    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_escalations()
    {
        var ct = TestContext.Current.CancellationToken;
        await api.AnOpenEscalationAsync("tenant-filter-a", "alice@contoso.example", ct);
        await api.AnOpenEscalationAsync("tenant-filter-b", "alice@contoso.example", ct);

        var seen = await QueryAsAsync("tenant-filter-a", db => db.Escalations.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-filter-a", Assert.Single(seen).TenantId.Value);
    }

    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_held_actions()
    {
        var ct = TestContext.Current.CancellationToken;
        await api.AHeldActionAsync("tenant-filter-held-a", "laptop-17", ct);
        await api.AHeldActionAsync("tenant-filter-held-b", "laptop-17", ct);

        var seen = await QueryAsAsync("tenant-filter-held-a", db => db.HeldActions.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-filter-held-a", Assert.Single(seen).TenantId.Value);
    }

    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_incidents()
    {
        var ct = TestContext.Current.CancellationToken;
        var mine = IncidentListApi.Opened("tenant-filter-incident-a", "alice@contoso.example", DateTimeOffset.UtcNow);
        var theirs = IncidentListApi.Opened("tenant-filter-incident-b", "alice@contoso.example", DateTimeOffset.UtcNow);
        await api.TellAsync(mine, ct, mine);
        await api.TellAsync(theirs, ct, theirs);
        await api.IncidentOnceAsync("tenant-filter-incident-a", mine.IncidentId, _ => true, ct);
        await api.IncidentOnceAsync("tenant-filter-incident-b", theirs.IncidentId, _ => true, ct);

        var seen = await QueryAsAsync("tenant-filter-incident-a", db => db.Incidents.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-filter-incident-a", Assert.Single(seen).TenantId.Value);
    }

    [Fact]
    public async Task A_query_without_a_current_tenant_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => QueryAsAsync(tenantId: null, db => db.Escalations.AsNoTracking().ToListAsync(ct)));
    }

    /// <summary>Runs a query against the API's own store as it runs while the API works for this tenant, or for none.</summary>
    private async Task<T> QueryAsAsync<T>(string? tenantId, Func<AnalystDbContext, Task<T>> query)
    {
        await using var scope = api.Services.CreateAsyncScope();
        if (tenantId is not null)
        {
            scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(new TenantId(tenantId));
        }

        return await query(scope.ServiceProvider.GetRequiredService<AnalystDbContext>());
    }
}
