using Sentra.Contracts;
using Sentra.Response.Application;
using GuardrailRule = Sentra.Response.Domain.GuardrailRule;

namespace Sentra.Tests.Response;

[Collection(ResponseWorkerTests.Name)]
public sealed class ExpiryTests(ResponseWorkerFixture worker)
{
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task A_held_action_nobody_decides_on_expires_and_is_announced_as_expired()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-expires", Short, ct);

        var expired = await worker.ActionOnceAsync("tenant-expires", "Expired", ct);

        Assert.Equal(held.Id, expired.Id);
        var announced = await worker.AnnouncementsOnceAsync(held.Id, expected: 2, ct);
        Assert.Equal(
            new ResponseActionExpired(
                new TenantId("tenant-expires"), held.Id, held.IncidentId, "isolate-device", "device", "laptop-17", ResponseWorkerFixture.Now),
            announced[1]);
    }

    [Fact]
    public async Task A_decision_arriving_after_the_expiry_leaves_the_action_expired()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-decides-late", Short, ct);
        await worker.ActionOnceAsync("tenant-decides-late", "Expired", ct);

        await worker.DecideAsync(Decided("tenant-decides-late", held.Id), "device", "laptop-17", ct);

        // Messages about one entity are handled in order: once this later request has its action, the decision has been handled.
        await RequestAsync("tenant-decides-late", ct);
        await worker.ActionsOnceAsync("tenant-decides-late", expected: 2, ct);
        var announced = await worker.AnnouncementsOnceAsync(held.Id, expected: 2, ct);
        Assert.Equal([typeof(ResponseActionHeld), typeof(ResponseActionExpired)], announced.Select(message => message.GetType()));
        Assert.Equal("Expired", (await worker.ActionsAsync("tenant-decides-late", ct)).Single(action => action.Id == held.Id).Status);
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-decides-late", ct));
    }

    [Fact]
    public async Task A_timeout_arriving_after_a_decision_changes_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-decides-in-time", TimeSpan.FromSeconds(4), ct);
        await worker.DecideAsync(Decided("tenant-decides-in-time", held.Id), "device", "laptop-17", ct);
        await worker.ActionOnceAsync("tenant-decides-in-time", "Executed", ct);

        await Task.Delay(TimeSpan.FromSeconds(6), ct);

        var announced = await worker.AnnouncementsOnceAsync(held.Id, expected: 3, ct);
        Assert.Equal(
            [typeof(ResponseActionHeld), typeof(ResponseActionApproved), typeof(ResponseActionExecuted)],
            announced.Select(message => message.GetType()));
        Assert.Equal("Executed", Assert.Single(await worker.ActionsAsync("tenant-decides-in-time", ct)).Status);
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-decides-in-time", ct));
    }

    [Fact]
    public async Task Of_a_decision_and_a_timeout_at_the_same_moment_the_first_to_save_stands_and_nothing_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-timeout-race", TimeSpan.FromMinutes(10), ct);

        // The timeout wins between the decision's read and its save, as it would on the worker's local queue.
        worker.Staged.AfterTheNextReadOf(held.Id, () => worker.SettleBehindTheWorkersBackAsync(held.Id, "Expired", ct));
        await worker.DecideAsync(Decided("tenant-timeout-race", held.Id), "device", "laptop-17", ct);

        await RequestAsync("tenant-timeout-race", ct);
        await worker.ActionsOnceAsync("tenant-timeout-race", expected: 2, ct);
        Assert.Equal("Expired", (await worker.ActionsAsync("tenant-timeout-race", ct)).Single(action => action.Id == held.Id).Status);
        Assert.IsType<ResponseActionHeld>(Assert.Single(await worker.AnnouncementsAsync(held.Id, ct)));
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-timeout-race", ct));

        // The decision read the action, lost the save, and read it again.
        Assert.Equal(2, worker.Staged.TimesRead(held.Id));
    }

    [Fact]
    public async Task Of_a_timeout_and_a_decision_at_the_same_moment_the_first_to_save_stands_and_nothing_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-decision-wins", TimeSpan.FromMinutes(10), ct);

        // The decision wins between the timeout's read and its save, as it would on the worker's Kafka listener.
        worker.Staged.AfterTheNextReadOf(held.Id, () => worker.SettleBehindTheWorkersBackAsync(held.Id, "Approved", ct));
        await worker.SendToWorkerAsync(new ExpireResponseAction("tenant-decision-wins", held.Id), ct);

        // The timeout read the action, lost the save, and read it again.
        await worker.ReadTimesAsync(held.Id, times: 2, ct);
        Assert.Equal("Approved", Assert.Single(await worker.ActionsAsync("tenant-decision-wins", ct)).Status);
        Assert.IsType<ResponseActionHeld>(Assert.Single(await worker.AnnouncementsAsync(held.Id, ct)));
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-decision-wins", ct));
    }

    [Fact]
    public async Task A_timeout_for_an_action_the_tenant_does_not_have_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;

        await worker.SendToWorkerAsync(new ExpireResponseAction("tenant-no-action-to-expire", Guid.CreateVersion7()), ct);

        await worker.DeadLettersOnceAsync("tenant-no-action-to-expire", expected: 1, ct);
        Assert.Empty(await worker.ActionsAsync("tenant-no-action-to-expire", ct));
    }

    [Fact]
    public async Task A_timeout_scheduled_before_the_worker_stops_expires_the_action_after_a_new_worker_starts()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-restart", TimeSpan.FromSeconds(15), ct);

        await worker.StopWorkerAsync();
        Assert.Equal("AwaitingApproval", Assert.Single(await worker.ActionsAsync("tenant-restart", ct)).Status);
        await worker.StartWorkerAsync(ct);

        Assert.Equal(held.Id, (await worker.ActionOnceAsync("tenant-restart", "Expired", ct)).Id);
    }

    private async Task<StoredAction> HeldAsync(string tenantId, TimeSpan timeLimit, CancellationToken ct)
    {
        await worker.SetPolicyAsync(tenantId, GuardrailRule.HoldForApproval, GuardrailRule.HoldForApproval, [], timeLimit, ct);
        await RequestAsync(tenantId, ct);
        return Assert.Single(await worker.ActionsOnceAsync(tenantId, expected: 1, ct));
    }

    private Task RequestAsync(string tenantId, CancellationToken ct) =>
        worker.PublishAsync(
            new RequestResponseAction(
                new TenantId(tenantId), Guid.CreateVersion7(), "device", "laptop-17", 0.97, ["Ransomware note found."], ResponseWorkerFixture.Now),
            ct);

    private static ApprovalDecided Decided(string tenantId, Guid actionId) =>
        new(new TenantId(tenantId), actionId, ApprovalDecisions.Approved, "alice", ResponseWorkerFixture.Now.AddMinutes(5));
}
