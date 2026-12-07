using Microsoft.AspNetCore.SignalR;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class ApprovalHubTests(AnalystApi api)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_browser_watching_a_tenant_is_told_when_an_action_is_held_with_its_deadline()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchApprovalsAsync("tenant-approvals-held", ct);
        var held = ApprovalApi.Held("tenant-approvals-held", "laptop-17", Nine);

        await api.AnnounceAsync(held, ct);

        var (message, told) = await watcher.ToldAsOnceAsync((_, action) => action.Id == held.ActionId, ct);
        Assert.Equal("ResponseActionHeld", message);
        Assert.Equal(
            new ListedHeldAction(
                held.ActionId, held.IncidentId, "isolate-device", "device", "laptop-17", held.Reason, Nine, Nine.AddHours(1), "awaiting-approval",
                DecidedBy: null),
            told);
    }

    [Theory]
    [InlineData("approve", "approved")]
    [InlineData("reject", "rejected")]
    public async Task A_browser_is_told_of_a_decision_with_who_made_it(string decide, string status)
    {
        var ct = TestContext.Current.CancellationToken;
        var tenantId = $"tenant-approvals-{decide}";
        await using var watcher = await api.WatchApprovalsAsync(tenantId, ct);
        var held = await api.AHeldActionAsync(tenantId, "laptop-17", ct);

        using var answer = decide == "approve"
            ? await api.ApproveAsync(tenantId, held.Id, "alice", ct)
            : await api.RejectAsync(tenantId, held.Id, "alice", ct);

        var (message, told) = await watcher.ToldAsOnceAsync((_, action) => action.Id == held.Id && action.Status == status, ct);
        Assert.Equal(("ApprovalDecided", "alice"), (message, told.DecidedBy));
    }

    [Fact]
    public async Task A_browser_is_told_when_an_action_expires()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchApprovalsAsync("tenant-approvals-expired", ct);
        var held = await api.AHeldActionAsync("tenant-approvals-expired", "laptop-17", ct);

        await api.AnnounceExpiryAsync("tenant-approvals-expired", held, ct);

        var (message, _) = await watcher.ToldAsOnceAsync((_, action) => action.Id == held.Id && action.Status == "expired", ct);
        Assert.Equal("ResponseActionExpired", message);
    }

    [Fact]
    public async Task A_refused_decision_tells_nobody()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-approvals-refused", "laptop-17", ct);
        using var first = await api.ApproveAsync("tenant-approvals-refused", held.Id, "alice", ct);
        await using var watcher = await api.WatchApprovalsAsync("tenant-approvals-refused", ct);

        using var second = await api.RejectAsync("tenant-approvals-refused", held.Id, "bob", ct);
        await Task.Delay(ApprovalApi.TimeForALateDuplicate, ct);

        Assert.Empty(watcher.Told);
    }

    [Fact]
    public async Task An_action_held_twice_is_told_once()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchApprovalsAsync("tenant-approvals-held-twice", ct);
        var held = ApprovalApi.Held("tenant-approvals-held-twice", "laptop-17", Nine);
        await api.AnnounceAsync(held, ct);
        await api.AnnounceAsync(held, ct);

        // Messages about one entity are handled in order: once this later action is told, both of the above were handled.
        var later = ApprovalApi.Held("tenant-approvals-held-twice", "laptop-17", Nine.AddMinutes(10));
        await api.AnnounceAsync(later, ct);
        await watcher.ToldOnceAsync(action => action.Id == later.ActionId, ct);

        Assert.Single(watcher.Told, action => action.Id == held.ActionId);
    }

    [Fact]
    public async Task An_expiry_announced_twice_is_told_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-approvals-expired-twice", "laptop-17", ct);
        await using var watcher = await api.WatchApprovalsAsync("tenant-approvals-expired-twice", ct);
        await api.AnnounceExpiryAsync("tenant-approvals-expired-twice", held, ct);
        await api.AnnounceExpiryAsync("tenant-approvals-expired-twice", held, ct);

        var later = ApprovalApi.Held("tenant-approvals-expired-twice", "laptop-17", Nine.AddMinutes(5));
        await api.AnnounceAsync(later, ct);
        await watcher.ToldOnceAsync(action => action.Id == later.ActionId, ct);

        Assert.Single(watcher.Told, action => action.Id == held.Id && action.Status == "expired");
    }

    [Fact]
    public async Task Holding_and_deciding_still_work_when_the_browsers_cannot_be_told()
    {
        var ct = TestContext.Current.CancellationToken;
        api.Unreachable.NobodyHears("tenant-approvals-nobody-hears");
        var held = await api.AHeldActionAsync("tenant-approvals-nobody-hears", "laptop-17", ct);

        using var approved = await api.ApproveAsync("tenant-approvals-nobody-hears", held.Id, "alice", ct);

        Assert.Equal(System.Net.HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Single(await api.DecisionsAsync(held.Id, ct));
        Assert.Equal(2, api.Unreachable.TimesTried("tenant-approvals-nobody-hears"));
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-approvals-nobody-hears", ct));
    }

    [Fact]
    public async Task A_browser_is_told_of_its_own_tenants_actions_only()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchApprovalsAsync("tenant-approvals-mine", ct);

        var theirs = await api.AHeldActionAsync("tenant-approvals-theirs", "laptop-17", ct);
        var mine = await api.AHeldActionAsync("tenant-approvals-mine", "laptop-17", ct);

        await watcher.ToldOnceAsync(action => action.Id == mine.Id, ct);
        Assert.DoesNotContain(watcher.Told, action => action.Id == theirs.Id);
    }

    [Fact]
    public async Task Watching_a_tenant_id_that_is_too_long_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchApprovalsAsync("tenant-approvals-valid", ct);

        await Assert.ThrowsAsync<HubException>(() => watcher.WatchTenantAsync(new string('t', 101), ct));
    }
}
