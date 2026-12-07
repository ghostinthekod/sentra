using Sentra.Contracts;
using Sentra.Response.Application;
using GuardrailRule = Sentra.Response.Domain.GuardrailRule;

namespace Sentra.Tests.Response;

[Collection(ResponseWorkerTests.Name)]
public sealed class ExecutionTests(ResponseWorkerFixture worker)
{
    [Fact]
    public async Task An_action_the_policy_approves_is_executed_once_and_announced_as_executed()
    {
        var ct = TestContext.Current.CancellationToken;

        var executed = await ApprovedByPolicyAsync("tenant-executes", "Executed", ct);

        Assert.Equal(
            new SimulatedRun(executed.Id, "IsolateDevice", "Device", "laptop-17"),
            Assert.Single(await worker.ExecutionsAsync("tenant-executes", ct)));
        var announced = await worker.AnnouncementsOnceAsync(executed.Id, expected: 2, ct);
        Assert.Equal([typeof(ResponseActionApproved), typeof(ResponseActionExecuted)], announced.Select(message => message.GetType()));
        Assert.Equal(
            new ResponseActionExecuted(
                new TenantId("tenant-executes"), executed.Id, executed.IncidentId, "isolate-device", "device", "laptop-17",
                ResponseWorkerFixture.Now),
            announced[1]);
        Assert.Equal(1, worker.StagedExecution.TimesAsked("tenant-executes"));
        Assert.Equal(
            "Carried out on device laptop-17. Recorded in the simulated environment; nothing outside Sentra was changed.",
            (await worker.AuditLogAsync(executed.Id, ct)).Single(entry => entry.Step == "executed").Detail);
    }

    [Fact]
    public async Task An_action_an_analyst_approves_is_executed_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-analyst-executes", ct);

        await worker.DecideAsync(Decided("tenant-analyst-executes", held.Id, ApprovalDecisions.Approved), "device", "laptop-17", ct);

        Assert.Equal(held.Id, (await worker.ActionOnceAsync("tenant-analyst-executes", "Executed", ct)).Id);
        Assert.Equal(held.Id, Assert.Single(await worker.ExecutionsAsync("tenant-analyst-executes", ct)).ActionId);
        var announced = await worker.AnnouncementsOnceAsync(held.Id, expected: 3, ct);
        Assert.Equal(
            [typeof(ResponseActionHeld), typeof(ResponseActionApproved), typeof(ResponseActionExecuted)],
            announced.Select(message => message.GetType()));
        Assert.Equal(1, worker.StagedExecution.TimesAsked("tenant-analyst-executes"));
    }

    [Fact]
    public async Task A_command_delivered_again_does_not_run_the_action_twice()
    {
        var ct = TestContext.Current.CancellationToken;
        var executed = await ApprovedByPolicyAsync("tenant-redelivers", "Executed", ct);

        await worker.SendToWorkerAsync(new ExecuteResponseAction("tenant-redelivers", executed.Id), ct);

        // The first command read the action once; the second one has read it now.
        await worker.ReadTimesAsync(executed.Id, times: 2, ct);
        Assert.Equal(1, worker.StagedExecution.TimesAsked("tenant-redelivers"));
        Assert.Single(await worker.ExecutionsAsync("tenant-redelivers", ct));
        Assert.Equal(2, (await worker.AnnouncementsOnceAsync(executed.Id, expected: 2, ct)).Count);
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-redelivers", ct));
    }

    [Fact]
    public async Task An_execution_whose_answer_is_lost_is_asked_for_again_and_changes_the_environment_once()
    {
        var ct = TestContext.Current.CancellationToken;
        worker.StagedExecution.LoseTheNextAnswer("tenant-loses-answer");

        var executed = await ApprovedByPolicyAsync("tenant-loses-answer", "Executed", ct);

        Assert.Equal(2, worker.StagedExecution.TimesAsked("tenant-loses-answer"));
        Assert.Equal(executed.Id, Assert.Single(await worker.ExecutionsAsync("tenant-loses-answer", ct)).ActionId);
        Assert.Equal(2, (await worker.AnnouncementsOnceAsync(executed.Id, expected: 2, ct)).Count);
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-loses-answer", ct));
    }

    [Fact]
    public async Task An_executor_that_fails_once_is_asked_again_and_the_action_is_executed()
    {
        var ct = TestContext.Current.CancellationToken;
        worker.StagedExecution.FailTheNext("tenant-fails-once", times: 1);

        var executed = await ApprovedByPolicyAsync("tenant-fails-once", "Executed", ct);

        Assert.Equal(2, worker.StagedExecution.TimesAsked("tenant-fails-once"));
        Assert.Single(await worker.ExecutionsAsync("tenant-fails-once", ct));
        Assert.Equal(
            [
                ("approved", "guardrail policy"),
                ("execution attempt failed", "executor"),
                ("executed", "executor"),
            ],
            (await worker.AuditLogAsync(executed.Id, ct)).Select(entry => (entry.Step, entry.Actor)));
    }

    [Fact]
    public async Task When_the_attempts_are_used_up_the_action_is_failed_and_announced_as_failed()
    {
        var ct = TestContext.Current.CancellationToken;
        worker.StagedExecution.FailTheNext("tenant-gives-up", times: 3);

        var failed = await ApprovedByPolicyAsync("tenant-gives-up", "Failed", ct);

        var announced = await worker.AnnouncementsOnceAsync(failed.Id, expected: 2, ct);
        Assert.Equal(
            new ResponseActionFailed(
                new TenantId("tenant-gives-up"), failed.Id, failed.IncidentId, "isolate-device", "device", "laptop-17",
                StagedExecution.Failure, ResponseWorkerFixture.Now),
            announced[1]);
        Assert.Equal(2, announced.Count);
        Assert.Equal(3, worker.StagedExecution.TimesAsked("tenant-gives-up"));
        Assert.Empty(await worker.ExecutionsAsync("tenant-gives-up", ct));
        Assert.Equal(
            [
                ("execution attempt failed", $"Attempt 1 of 3: {StagedExecution.Failure}"),
                ("execution attempt failed", $"Attempt 2 of 3: {StagedExecution.Failure}"),
                ("execution attempt failed", $"Attempt 3 of 3: {StagedExecution.Failure}"),
                ("failed", StagedExecution.Failure),
            ],
            (await worker.AuditLogAsync(failed.Id, ct)).Skip(1).Select(entry => (entry.Step, entry.Detail)));
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-gives-up", ct));
    }

    [Fact]
    public async Task An_action_an_analyst_rejected_is_never_executed()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-rejects", ct);
        await worker.DecideAsync(Decided("tenant-rejects", held.Id, ApprovalDecisions.Rejected), "device", "laptop-17", ct);
        await worker.ActionOnceAsync("tenant-rejects", "Blocked", ct);

        await worker.SendToWorkerAsync(new ExecuteResponseAction("tenant-rejects", held.Id), ct);

        // The decision read the action once; the command has read it now.
        await worker.ReadTimesAsync(held.Id, times: 2, ct);
        Assert.Equal(0, worker.StagedExecution.TimesAsked("tenant-rejects"));
        Assert.Equal("Blocked", Assert.Single(await worker.ActionsAsync("tenant-rejects", ct)).Status);
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-rejects", ct));
    }

    [Fact]
    public async Task An_action_that_still_awaits_approval_is_not_executed()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-still-held", ct);

        await worker.SendToWorkerAsync(new ExecuteResponseAction("tenant-still-held", held.Id), ct);

        await worker.ReadTimesAsync(held.Id, times: 1, ct);
        Assert.Equal(0, worker.StagedExecution.TimesAsked("tenant-still-held"));
        Assert.Equal("AwaitingApproval", Assert.Single(await worker.ActionsAsync("tenant-still-held", ct)).Status);
    }

    [Fact]
    public async Task Of_two_deliveries_at_the_same_moment_one_save_stands_and_nothing_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;

        // Another delivery records the execution between this one's call to the executor and its save.
        worker.StagedExecution.AfterTheNext(
            "tenant-execution-race", actionId => worker.SettleBehindTheWorkersBackAsync(actionId, "Executed", ct));

        var executed = await ApprovedByPolicyAsync("tenant-execution-race", "Executed", ct);

        // The command read the action, lost the save, and read it again: executed already, so the executor is not asked twice.
        await worker.ReadTimesAsync(executed.Id, times: 2, ct);
        Assert.Equal(1, worker.StagedExecution.TimesAsked("tenant-execution-race"));
        Assert.IsType<ResponseActionApproved>(Assert.Single(await worker.AnnouncementsAsync(executed.Id, ct)));

        // The save that lost stored nothing: no step, and so no audit entry for it.
        Assert.Equal("approved", Assert.Single(await worker.AuditLogAsync(executed.Id, ct)).Step);
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-execution-race", ct));
    }

    [Fact]
    public async Task An_approval_delivered_twice_does_not_run_the_action_twice()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-approved-twice", ct);
        var approval = Decided("tenant-approved-twice", held.Id, ApprovalDecisions.Approved);

        await worker.DecideAsync(approval, "device", "laptop-17", ct);
        await worker.DecideAsync(approval, "device", "laptop-17", ct);

        // Messages about one entity are handled in order: once this later request has its action, both approvals have been handled.
        await RequestAsync("tenant-approved-twice", ct);
        await worker.ActionsOnceAsync("tenant-approved-twice", expected: 2, ct);
        await worker.ActionOnceAsync("tenant-approved-twice", "Executed", ct);
        Assert.Equal(3, (await worker.AnnouncementsOnceAsync(held.Id, expected: 3, ct)).Count);
        Assert.Equal(1, worker.StagedExecution.TimesAsked("tenant-approved-twice"));
        Assert.Single(await worker.ExecutionsAsync("tenant-approved-twice", ct));
        Assert.Equal(["held", "approved", "executed"], (await worker.AuditLogAsync(held.Id, ct)).Select(entry => entry.Step));
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-approved-twice", ct));
    }

    [Fact]
    public async Task An_executor_that_cannot_be_reached_leaves_the_action_approved_and_the_command_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        worker.StagedExecution.MakeUnreachable("tenant-unreachable");

        var approved = await ApprovedByPolicyAsync("tenant-unreachable", "Approved", ct);

        await worker.DeadLettersOnceAsync("tenant-unreachable", expected: 1, ct);
        Assert.Equal("Approved", Assert.Single(await worker.ActionsAsync("tenant-unreachable", ct)).Status);
        Assert.Empty(await worker.ExecutionsAsync("tenant-unreachable", ct));
        Assert.Equal("approved", Assert.Single(await worker.AuditLogAsync(approved.Id, ct)).Step);
    }

    [Fact]
    public async Task A_command_for_an_action_the_tenant_does_not_have_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;

        await worker.SendToWorkerAsync(new ExecuteResponseAction("tenant-no-action-to-execute", Guid.CreateVersion7()), ct);

        await worker.DeadLettersOnceAsync("tenant-no-action-to-execute", expected: 1, ct);
        Assert.Equal(0, worker.StagedExecution.TimesAsked("tenant-no-action-to-execute"));
    }

    private async Task<StoredAction> ApprovedByPolicyAsync(string tenantId, string endsAs, CancellationToken ct)
    {
        await worker.SetPolicyAsync(tenantId, GuardrailRule.Approve, GuardrailRule.Approve, [], ct);
        await RequestAsync(tenantId, ct);
        return await worker.ActionOnceAsync(tenantId, endsAs, ct);
    }

    /// <summary>A tenant without a policy has its action held.</summary>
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

    private static ApprovalDecided Decided(string tenantId, Guid actionId, string decision) =>
        new(new TenantId(tenantId), actionId, decision, "alice", ResponseWorkerFixture.Now.AddMinutes(5));
}
