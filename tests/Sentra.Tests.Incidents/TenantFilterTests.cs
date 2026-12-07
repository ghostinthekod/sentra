using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Contracts;
using Sentra.Incidents.Application;
using Sentra.Incidents.Infrastructure.Persistence;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class TenantFilterTests(PipelineWorkerFixture worker)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_incidents()
    {
        var ct = TestContext.Current.CancellationToken;
        var mine = Alert("tenant-filter-a");
        var theirs = Alert("tenant-filter-b");
        await worker.PublishAsync(mine, ct);
        await worker.PublishAsync(theirs, ct);
        await worker.IncidentsOnceAlertIsHandledAsync("tenant-filter-a", mine.AlertId, ct);
        await worker.IncidentsOnceAlertIsHandledAsync("tenant-filter-b", theirs.AlertId, ct);

        var seen = await QueryAsAsync("tenant-filter-a", db => db.Incidents.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-filter-a", Assert.Single(seen).TenantId.Value);
    }

    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_sign_ins()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.AddSignInAsync("tenant-filter-c", "alice@contoso.example", Nine, "Hungary", "Budapest", ct);
        await worker.AddSignInAsync("tenant-filter-d", "alice@contoso.example", Nine, "Hungary", "Budapest", ct);

        var seen = await QueryAsAsync("tenant-filter-c", db => db.SignIns.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-filter-c", Assert.Single(seen).TenantId.Value);
    }

    [Fact]
    public async Task A_query_without_a_current_tenant_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => QueryAsAsync(tenantId: null, db => db.Incidents.AsNoTracking().ToListAsync(ct)));
    }

    /// <summary>Runs a query against the worker's own store as it runs while the worker works for this tenant, or for none.</summary>
    private async Task<T> QueryAsAsync<T>(string? tenantId, Func<IncidentsDbContext, Task<T>> query)
    {
        await using var scope = worker.CreateWorkerScope();
        if (tenantId is not null)
        {
            scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(new Sentra.Incidents.Domain.TenantId(tenantId));
        }

        return await query(scope.ServiceProvider.GetRequiredService<IncidentsDbContext>());
    }

    private static AlertReceived Alert(string tenantId) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "user", "alice@contoso.example",
            "Many failed sign-ins", "medium", Nine.AddMinutes(-2), Nine);
}
