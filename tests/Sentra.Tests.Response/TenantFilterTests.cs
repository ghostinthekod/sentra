using Microsoft.EntityFrameworkCore;
using Sentra.Contracts;
using GuardrailRule = Sentra.Response.Domain.GuardrailRule;

namespace Sentra.Tests.Response;

[Collection(ResponseWorkerTests.Name)]
public sealed class TenantFilterTests(ResponseWorkerFixture worker)
{
    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_response_actions()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.PublishAsync(Request("tenant-filter-a"), ct);
        await worker.PublishAsync(Request("tenant-filter-b"), ct);
        await worker.ActionsOnceAsync("tenant-filter-a", expected: 1, ct);
        await worker.ActionsOnceAsync("tenant-filter-b", expected: 1, ct);

        var seen = await worker.QueryAsAsync("tenant-filter-a", db => db.Actions.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-filter-a", Assert.Single(seen).TenantId.Value);
    }

    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_guardrail_policy()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.SetPolicyAsync("tenant-filter-c", GuardrailRule.Approve, GuardrailRule.Approve, [], ct);
        await worker.SetPolicyAsync("tenant-filter-d", GuardrailRule.Block, GuardrailRule.Block, [], ct);

        var seen = await worker.QueryAsAsync("tenant-filter-c", db => db.Policies.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-filter-c", Assert.Single(seen).TenantId.Value);
    }

    [Fact]
    public async Task A_query_without_a_current_tenant_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => worker.QueryAsAsync(tenantId: null, db => db.Actions.AsNoTracking().ToListAsync(ct)));
    }

    private static RequestResponseAction Request(string tenantId) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), "device", "laptop-17", 0.9, ["Most severe alert is critical"],
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
}
