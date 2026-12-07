namespace Sentra.Tests.Response.Domain;

public sealed class GuardrailPolicyTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Laptop = new(EntityKind.Device, "laptop-17");
    private static readonly Entity Bob = new(EntityKind.User, "bob@tenant-a.example");

    [Theory]
    [InlineData(GuardrailRule.Approve, GuardrailOutcome.Approved)]
    [InlineData(GuardrailRule.Block, GuardrailOutcome.Blocked)]
    [InlineData(GuardrailRule.HoldForApproval, GuardrailOutcome.HeldForApproval)]
    public void The_rule_for_isolating_a_device_decides_on_isolating_a_device(GuardrailRule rule, GuardrailOutcome expected)
    {
        var policy = new GuardrailPolicy(TenantA, isolateDevice: rule, disableUser: Another(rule), protectedEntities: []);

        Assert.Equal(expected, policy.Decide(ResponseActionKind.IsolateDevice, Laptop).Outcome);
    }

    [Theory]
    [InlineData(GuardrailRule.Approve, GuardrailOutcome.Approved)]
    [InlineData(GuardrailRule.Block, GuardrailOutcome.Blocked)]
    [InlineData(GuardrailRule.HoldForApproval, GuardrailOutcome.HeldForApproval)]
    public void The_rule_for_disabling_a_user_decides_on_disabling_a_user(GuardrailRule rule, GuardrailOutcome expected)
    {
        var policy = new GuardrailPolicy(TenantA, isolateDevice: Another(rule), disableUser: rule, protectedEntities: []);

        Assert.Equal(expected, policy.Decide(ResponseActionKind.DisableUser, Bob).Outcome);
    }

    [Fact]
    public void A_decision_says_why_in_words_that_name_the_action_and_the_rule()
    {
        var policy = new GuardrailPolicy(TenantA, GuardrailRule.Approve, GuardrailRule.HoldForApproval, []);

        Assert.Equal("The tenant's guardrail policy approves isolating a device.", policy.Decide(ResponseActionKind.IsolateDevice, Laptop).Reason);
        Assert.Equal(
            "The tenant's guardrail policy holds disabling a user for an analyst's approval.",
            policy.Decide(ResponseActionKind.DisableUser, Bob).Reason);
        Assert.Equal(
            "The tenant's guardrail policy blocks isolating a device.",
            new GuardrailPolicy(TenantA, GuardrailRule.Block, GuardrailRule.Approve, []).Decide(ResponseActionKind.IsolateDevice, Laptop).Reason);
    }

    [Fact]
    public void A_protected_entity_is_never_acted_on_whatever_the_rule_says()
    {
        var policy = new GuardrailPolicy(TenantA, GuardrailRule.Approve, GuardrailRule.Approve, [Bob]);

        var decision = policy.Decide(ResponseActionKind.DisableUser, Bob);

        Assert.Equal(GuardrailOutcome.Blocked, decision.Outcome);
        Assert.Equal("user bob@tenant-a.example is protected by the tenant's guardrail policy.", decision.Reason);
        Assert.Equal(GuardrailOutcome.Approved, policy.Decide(ResponseActionKind.IsolateDevice, Laptop).Outcome);
    }

    [Fact]
    public void A_tenant_that_has_set_no_policy_has_every_action_held_for_approval()
    {
        var policy = GuardrailPolicy.HoldEverything(TenantA);

        Assert.Equal(TenantA, policy.TenantId);
        Assert.Equal(GuardrailOutcome.HeldForApproval, policy.Decide(ResponseActionKind.IsolateDevice, Laptop).Outcome);
        Assert.Equal(GuardrailOutcome.HeldForApproval, policy.Decide(ResponseActionKind.DisableUser, Bob).Outcome);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_decision_has_a_reason(string blank)
    {
        Assert.Throws<ArgumentException>(() => new GuardrailDecision(GuardrailOutcome.Blocked, blank));
    }

    // Any rule but this one, so a test fails when the policy looks at the wrong kind of action.
    private static GuardrailRule Another(GuardrailRule rule) => rule == GuardrailRule.Approve ? GuardrailRule.Block : GuardrailRule.Approve;

    [Fact]
    public void A_policy_decides_only_on_the_kinds_of_action_it_has_a_rule_for()
    {
        var policy = GuardrailPolicy.HoldEverything(new TenantId("tenant-a"));

        Assert.Throws<ArgumentOutOfRangeException>(() => policy.Decide((ResponseActionKind)99, new Entity(EntityKind.Device, "laptop-17")));
    }
}
