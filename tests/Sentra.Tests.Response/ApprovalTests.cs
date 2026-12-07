using Sentra.Contracts;

namespace Sentra.Tests.Response;

[Collection(ResponseWorkerTests.Name)]
public sealed class ApprovalTests(ResponseWorkerFixture worker)
{
    private static readonly DateTimeOffset DecidedAt = ResponseWorkerFixture.Now.AddMinutes(5);

    [Fact]
    public async Task An_analysts_approval_makes_the_held_action_approved_and_announces_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-approval", ct);

        await worker.DecideAsync(Decided("tenant-approval", held.Id, ApprovalDecisions.Approved, "alice"), "device", "laptop-17", ct);

        var announced = await worker.AnnouncementsOnceAsync(held.Id, expected: 2, ct);
        Assert.Equal(
            new ResponseActionApproved(
                new TenantId("tenant-approval"), held.Id, held.IncidentId, "isolate-device", "device", "laptop-17",
                "Approved by analyst alice.", DecidedAt),
            announced[1]);

        // An approved action goes on to be executed.
        Assert.Equal(held.Id, (await worker.ActionOnceAsync("tenant-approval", "Executed", ct)).Id);
    }

    [Fact]
    public async Task An_analysts_rejection_makes_the_held_action_blocked_and_announces_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-rejection", ct);

        await worker.DecideAsync(Decided("tenant-rejection", held.Id, ApprovalDecisions.Rejected, "alice"), "device", "laptop-17", ct);

        var announced = await worker.AnnouncementsOnceAsync(held.Id, expected: 2, ct);
        Assert.Equal(
            new ResponseActionBlocked(
                new TenantId("tenant-rejection"), held.Id, held.IncidentId, "isolate-device", "device", "laptop-17",
                "Rejected by analyst alice.", DecidedAt),
            announced[1]);
        Assert.Equal("Blocked", Assert.Single(await worker.ActionsAsync("tenant-rejection", ct)).Status);
    }

    [Fact]
    public async Task A_second_decision_on_the_same_action_is_ignored()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-decides-twice", ct);

        await worker.DecideAsync(Decided("tenant-decides-twice", held.Id, ApprovalDecisions.Approved, "alice"), "device", "laptop-17", ct);
        await worker.DecideAsync(Decided("tenant-decides-twice", held.Id, ApprovalDecisions.Rejected, "carol"), "device", "laptop-17", ct);

        // Messages about one entity are handled in order: once this later request has its action, both decisions have been handled.
        await RequestAsync("tenant-decides-twice", ct);
        await worker.ActionsOnceAsync("tenant-decides-twice", expected: 2, ct);

        // The approval stands, so the action goes on to be executed; the rejection that came second changed nothing.
        var announced = await worker.AnnouncementsOnceAsync(held.Id, expected: 3, ct);
        Assert.Equal(
            [typeof(ResponseActionHeld), typeof(ResponseActionApproved), typeof(ResponseActionExecuted)],
            announced.Select(message => message.GetType()));
        Assert.Equal("Executed", (await worker.ActionsAsync("tenant-decides-twice", ct)).Single(action => action.Id == held.Id).Status);
        Assert.Equal(1, worker.StagedExecution.TimesAsked("tenant-decides-twice"));
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-decides-twice", ct));
    }

    [Fact]
    public async Task A_decision_that_names_another_tenant_does_not_touch_the_action_and_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-owner", ct);

        await worker.DecideAsync(Decided("tenant-intruder", held.Id, ApprovalDecisions.Approved, "mallory"), "device", "laptop-17", ct);

        await worker.DeadLettersOnceAsync("tenant-intruder", expected: 1, ct);
        Assert.Equal("AwaitingApproval", Assert.Single(await worker.ActionsAsync("tenant-owner", ct)).Status);
    }

    [Fact]
    public async Task A_decision_on_an_action_the_tenant_does_not_have_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;

        await worker.DecideAsync(Decided("tenant-no-such-action", Guid.CreateVersion7(), ApprovalDecisions.Approved, "alice"), "device", "laptop-17", ct);

        await worker.DeadLettersOnceAsync("tenant-no-such-action", expected: 1, ct);
        Assert.Empty(await worker.ActionsAsync("tenant-no-such-action", ct));
    }

    [Fact]
    public async Task A_decision_the_contract_does_not_know_is_set_aside_and_the_action_keeps_waiting()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-odd-decision", ct);

        await worker.DecideAsync(Decided("tenant-odd-decision", held.Id, "maybe", "alice"), "device", "laptop-17", ct);

        await worker.DeadLettersOnceAsync("tenant-odd-decision", expected: 1, ct);
        Assert.Equal("AwaitingApproval", Assert.Single(await worker.ActionsAsync("tenant-odd-decision", ct)).Status);
    }

    /// <summary>A tenant without a policy has its action held: the worker's own way into the state under test.</summary>
    private async Task<StoredAction> HeldAsync(string tenantId, CancellationToken ct)
    {
        await RequestAsync(tenantId, ct);
        return Assert.Single(await worker.ActionsOnceAsync(tenantId, expected: 1, ct));
    }

    private Task RequestAsync(string tenantId, CancellationToken ct) =>
        worker.PublishAsync(
            new RequestResponseAction(
                new TenantId(tenantId), Guid.CreateVersion7(), "device", "laptop-17", 0.97, ["Ransomware note found."], ResponseWorkerFixture.Now),
            ct);

    private static ApprovalDecided Decided(string tenantId, Guid actionId, string decision, string analyst) =>
        new(new TenantId(tenantId), actionId, decision, analyst, DecidedAt);
}
