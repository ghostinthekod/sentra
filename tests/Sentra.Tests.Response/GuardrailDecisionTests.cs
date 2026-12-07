using Sentra.Contracts;
using Entity = Sentra.Response.Domain.Entity;
using EntityKind = Sentra.Response.Domain.EntityKind;
using GuardrailPolicy = Sentra.Response.Domain.GuardrailPolicy;
using GuardrailRule = Sentra.Response.Domain.GuardrailRule;

namespace Sentra.Tests.Response;

[Collection(ResponseWorkerTests.Name)]
public sealed class GuardrailDecisionTests(ResponseWorkerFixture worker)
{
    [Fact]
    public async Task An_action_the_tenants_policy_approves_is_stored_with_the_decision_and_announced_as_approved()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.SetPolicyAsync("tenant-approves", GuardrailRule.Approve, GuardrailRule.Block, [], ct);
        var request = Request("tenant-approves", "device", "laptop-17");

        await worker.PublishAsync(request, ct);

        // An approved action goes on to be executed; what the policy decided stays on it.
        var stored = await worker.ActionOnceAsync("tenant-approves", "Executed", ct);
        Assert.Equal(
            (request.IncidentId, "IsolateDevice", "Device", "laptop-17", "Executed", "Approved", ResponseWorkerFixture.Now),
            (stored.IncidentId, stored.Kind, stored.TargetKind, stored.TargetId, stored.Status, stored.DecisionOutcome, stored.RequestedAt));
        Assert.Equal("The tenant's guardrail policy approves isolating a device.", stored.DecisionReason);
        var approved = Assert.IsType<ResponseActionApproved>((await worker.AnnouncementsOnceAsync(stored.Id, expected: 2, ct))[0]);
        Assert.Equal(
            new ResponseActionApproved(
                new TenantId("tenant-approves"), stored.Id, request.IncidentId, "isolate-device", "device", "laptop-17",
                stored.DecisionReason, ResponseWorkerFixture.Now),
            approved);
    }

    [Fact]
    public async Task An_action_the_tenants_policy_blocks_is_stored_and_announced_as_blocked_and_nothing_fails()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.SetPolicyAsync("tenant-blocks", GuardrailRule.Approve, GuardrailRule.Block, [], ct);
        var request = Request("tenant-blocks", "user", "bob@contoso.example");

        await worker.PublishAsync(request, ct);

        var stored = Assert.Single(await worker.ActionsOnceAsync("tenant-blocks", expected: 1, ct));
        Assert.Equal(("DisableUser", "User", "Blocked", "Blocked"), (stored.Kind, stored.TargetKind, stored.Status, stored.DecisionOutcome));
        var blocked = Assert.IsType<ResponseActionBlocked>(Assert.Single(await worker.AnnouncementsAsync(stored.Id, ct)));
        Assert.Equal(
            new ResponseActionBlocked(
                new TenantId("tenant-blocks"), stored.Id, request.IncidentId, "disable-user", "user", "bob@contoso.example",
                "The tenant's guardrail policy blocks disabling a user.", ResponseWorkerFixture.Now),
            blocked);
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-blocks", ct));
    }

    [Fact]
    public async Task A_tenant_without_a_policy_has_its_action_held_for_approval()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = Request("tenant-without-policy", "device", "laptop-17");

        await worker.PublishAsync(request, ct);

        var stored = Assert.Single(await worker.ActionsOnceAsync("tenant-without-policy", expected: 1, ct));
        Assert.Equal(("AwaitingApproval", "HeldForApproval"), (stored.Status, stored.DecisionOutcome));
        var held = Assert.IsType<ResponseActionHeld>(Assert.Single(await worker.AnnouncementsAsync(stored.Id, ct)));
        Assert.Equal(
            new ResponseActionHeld(
                new TenantId("tenant-without-policy"), stored.Id, request.IncidentId, "isolate-device", "device", "laptop-17",
                "The tenant's guardrail policy holds isolating a device for an analyst's approval.", ResponseWorkerFixture.Now,
                ResponseWorkerFixture.Now + GuardrailPolicy.DefaultApprovalTimeLimit),
            held);
    }

    [Fact]
    public async Task An_entity_the_policy_protects_is_not_acted_on()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.SetPolicyAsync("tenant-protects", GuardrailRule.Approve, GuardrailRule.Approve, [new Entity(EntityKind.Device, "dc-01")], ct);

        await worker.PublishAsync(Request("tenant-protects", "device", "dc-01"), ct);
        await worker.PublishAsync(Request("tenant-protects", "device", "laptop-17"), ct);

        var stored = await worker.ActionsOnceAsync("tenant-protects", expected: 2, ct);
        var protectedOne = Assert.Single(stored, action => action.TargetId == "dc-01");
        Assert.Equal(("Blocked", "device dc-01 is protected by the tenant's guardrail policy."), (protectedOne.Status, protectedOne.DecisionReason));
        Assert.Equal("laptop-17", (await worker.ActionOnceAsync("tenant-protects", "Executed", ct)).TargetId);
        Assert.DoesNotContain(await worker.ExecutionsAsync("tenant-protects", ct), run => run.TargetId == "dc-01");
    }

    [Fact]
    public async Task One_tenants_policy_does_not_decide_for_another_tenant()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.SetPolicyAsync("tenant-with-own-policy", GuardrailRule.Approve, GuardrailRule.Approve, [], ct);

        await worker.PublishAsync(Request("tenant-with-own-policy", "device", "laptop-17"), ct);
        await worker.PublishAsync(Request("tenant-next-door", "device", "laptop-17"), ct);

        await worker.ActionOnceAsync("tenant-with-own-policy", "Executed", ct);
        Assert.Equal("AwaitingApproval", Assert.Single(await worker.ActionsOnceAsync("tenant-next-door", expected: 1, ct)).Status);
    }

    [Fact]
    public async Task An_incident_that_asks_twice_gets_one_action_and_one_announcement()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = Request("tenant-asked-twice", "device", "laptop-17");
        await worker.PublishAsync(request, ct);
        await worker.PublishAsync(request with { RequestedAt = request.RequestedAt.AddMinutes(5) }, ct);

        // Messages about one entity are handled in order: once this later incident has its action, both of the above are handled.
        var later = Request("tenant-asked-twice", "device", "laptop-17");
        await worker.PublishAsync(later, ct);

        var stored = await worker.ActionsOnceAsync("tenant-asked-twice", expected: 2, ct);
        var first = Assert.Single(stored, action => action.IncidentId == request.IncidentId);
        Assert.Single(await worker.AnnouncementsAsync(first.Id, ct));
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-asked-twice", ct));
    }

    private static RequestResponseAction Request(string tenantId, string entityKind, string entityId) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), entityKind, entityId, 0.9, ["Most severe alert is critical"],
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
}
