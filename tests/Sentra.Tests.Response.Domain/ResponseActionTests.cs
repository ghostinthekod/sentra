namespace Sentra.Tests.Response.Domain;

public sealed class ResponseActionTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Laptop = new(EntityKind.Device, "laptop-17");
    private static readonly Entity Bob = new(EntityKind.User, "bob@tenant-a.example");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_device_is_answered_by_isolating_it_and_a_user_by_disabling_them()
    {
        var policy = GuardrailPolicy.HoldEverything(TenantA);

        Assert.Equal(ResponseActionKind.IsolateDevice, Requested(Laptop, policy).Kind);
        Assert.Equal(ResponseActionKind.DisableUser, Requested(Bob, policy).Kind);
    }

    [Fact]
    public void A_requested_action_belongs_to_the_policys_tenant_and_the_incident_and_targets_its_entity()
    {
        var id = ResponseActionId.New();
        var incidentId = new IncidentId(Guid.CreateVersion7());

        var action = ResponseAction.Request(id, incidentId, Laptop, GuardrailPolicy.HoldEverything(TenantA), Nine);

        Assert.Equal((id, TenantA, incidentId, Laptop, Nine), (action.Id, action.TenantId, action.IncidentId, action.Target, action.RequestedAt));
    }

    [Theory]
    [InlineData(GuardrailRule.Approve, ResponseActionStatus.Approved)]
    [InlineData(GuardrailRule.Block, ResponseActionStatus.Blocked)]
    [InlineData(GuardrailRule.HoldForApproval, ResponseActionStatus.AwaitingApproval)]
    public void The_policy_decides_at_once_and_the_decision_and_its_reason_stay_with_the_action(GuardrailRule rule, ResponseActionStatus expected)
    {
        var policy = new GuardrailPolicy(TenantA, isolateDevice: rule, disableUser: rule, protectedEntities: []);

        var action = Requested(Laptop, policy);

        Assert.Equal(expected, action.Status);
        Assert.Equal(policy.Decide(ResponseActionKind.IsolateDevice, Laptop), action.Decision);
    }

    [Fact]
    public void An_approved_action_is_announced_as_approved()
    {
        var action = Requested(Laptop, new GuardrailPolicy(TenantA, GuardrailRule.Approve, GuardrailRule.Approve, []));

        var raised = Assert.IsType<ResponseActionApproved>(Assert.Single(action.DomainEvents));
        Assert.Equal(new ResponseActionApproved(action.Id, TenantA, action.IncidentId, action.Kind, Laptop, action.Decision.Reason, Nine, DecidedBy: null), raised);
    }

    [Fact]
    public void A_blocked_action_is_announced_as_blocked_with_the_reason()
    {
        var action = Requested(Bob, new GuardrailPolicy(TenantA, GuardrailRule.Approve, GuardrailRule.Approve, [Bob]));

        var raised = Assert.IsType<ResponseActionBlocked>(Assert.Single(action.DomainEvents));
        Assert.Equal(new ResponseActionBlocked(action.Id, TenantA, action.IncidentId, action.Kind, Bob, action.Decision.Reason, Nine, DecidedBy: null), raised);
    }

    [Fact]
    public void A_held_action_is_announced_as_held_with_the_deadline_for_a_decision()
    {
        var action = Requested(Bob, new GuardrailPolicy(TenantA, GuardrailRule.HoldForApproval, GuardrailRule.HoldForApproval, [], TimeSpan.FromMinutes(15)));

        var raised = Assert.IsType<ResponseActionHeld>(Assert.Single(action.DomainEvents));
        Assert.Equal(
            new ResponseActionHeld(action.Id, TenantA, action.IncidentId, action.Kind, Bob, action.Decision.Reason, Nine, Nine.AddMinutes(15)),
            raised);
    }

    private static ResponseAction Requested(Entity target, GuardrailPolicy policy) =>
        ResponseAction.Request(ResponseActionId.New(), new IncidentId(Guid.CreateVersion7()), target, policy, Nine);

    [Fact]
    public void An_entity_of_a_kind_nothing_can_be_done_to_gets_no_response_action()
    {
        var unknown = new Entity((EntityKind)99, "printer-3");

        Assert.Throws<ArgumentOutOfRangeException>(() => ResponseAction.Request(
            ResponseActionId.New(), new IncidentId(Guid.CreateVersion7()), unknown, GuardrailPolicy.HoldEverything(new TenantId("tenant-a")),
            DateTimeOffset.UnixEpoch));
    }
}
