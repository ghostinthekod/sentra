using Microsoft.EntityFrameworkCore;
using Sentra.Contracts;
using GuardrailRule = Sentra.Response.Domain.GuardrailRule;

namespace Sentra.Tests.Response;

[Collection(ResponseWorkerTests.Name)]
public sealed class AuditLogTests(ResponseWorkerFixture worker)
{
    private static readonly DateTimeOffset DecidedAt = ResponseWorkerFixture.Now.AddMinutes(5);

    [Fact]
    public async Task The_audit_log_holds_every_step_of_an_action_an_analyst_approved_with_who_did_it_and_when()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-audited", ct);
        await worker.DecideAsync(Decided("tenant-audited", held.Id, ApprovalDecisions.Approved), "device", "laptop-17", ct);
        await worker.ActionOnceAsync("tenant-audited", "Executed", ct);

        Assert.Equal(
            [
                new AuditLine("tenant-audited", "held", "guardrail policy", held.DecisionReason, ResponseWorkerFixture.Now),
                new AuditLine("tenant-audited", "approved", "analyst alice", "Approved by analyst alice.", DecidedAt),
                new AuditLine("tenant-audited", "executed", "executor",
                    "Carried out on device laptop-17. Recorded in the simulated environment; nothing outside Sentra was changed.",
                    ResponseWorkerFixture.Now),
            ],
            await worker.AuditLogAsync(held.Id, ct));
    }

    [Fact]
    public async Task The_audit_log_names_the_analyst_who_rejected_an_action()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await HeldAsync("tenant-audits-rejection", ct);
        await worker.DecideAsync(Decided("tenant-audits-rejection", held.Id, ApprovalDecisions.Rejected), "device", "laptop-17", ct);
        await worker.ActionOnceAsync("tenant-audits-rejection", "Blocked", ct);

        Assert.Equal(
            new AuditLine("tenant-audits-rejection", "blocked", "analyst alice", "Rejected by analyst alice.", DecidedAt),
            (await worker.AuditLogAsync(held.Id, ct))[^1]);
    }

    [Fact]
    public async Task The_audit_log_says_the_approval_time_limit_expired_an_action()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.SetPolicyAsync(
            "tenant-audits-expiry", GuardrailRule.HoldForApproval, GuardrailRule.HoldForApproval, [], TimeSpan.FromSeconds(2), ct);
        await RequestAsync("tenant-audits-expiry", ct);
        var expired = await worker.ActionOnceAsync("tenant-audits-expiry", "Expired", ct);

        Assert.Equal(
            [
                ("held", "guardrail policy"),
                ("expired", "approval time limit"),
            ],
            (await worker.AuditLogAsync(expired.Id, ct)).Select(entry => (entry.Step, entry.Actor)));
    }

    [Fact]
    public async Task The_audit_log_says_the_guardrail_policy_blocked_an_action()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.SetPolicyAsync("tenant-audits-block", GuardrailRule.Block, GuardrailRule.Block, [], ct);
        await RequestAsync("tenant-audits-block", ct);
        var blocked = Assert.Single(await worker.ActionsOnceAsync("tenant-audits-block", expected: 1, ct));

        Assert.Equal(
            new AuditLine("tenant-audits-block", "blocked", "guardrail policy", blocked.DecisionReason, ResponseWorkerFixture.Now),
            Assert.Single(await worker.AuditLogAsync(blocked.Id, ct)));
    }

    [Fact]
    public async Task A_query_that_names_no_tenant_sees_only_the_current_tenants_audit_entries()
    {
        var ct = TestContext.Current.CancellationToken;
        await HeldAsync("tenant-audit-a", ct);
        await HeldAsync("tenant-audit-b", ct);

        var seen = await worker.QueryAsAsync("tenant-audit-a", db => db.AuditEntries.AsNoTracking().ToListAsync(ct));

        Assert.Equal("tenant-audit-a", Assert.Single(seen).TenantId.Value);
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
        new(new TenantId(tenantId), actionId, decision, "alice", DecidedAt);
}
