namespace Sentra.Tests.Response.Domain;

public sealed class ResponseActionExpiryTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Laptop = new(EntityKind.Device, "laptop-17");
    private static readonly AnalystId Alice = new("alice");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ten = Nine.AddHours(1);

    [Fact]
    public void A_tenant_without_a_policy_gives_an_analyst_an_hour_to_decide() =>
        Assert.Equal(TimeSpan.FromHours(1), GuardrailPolicy.HoldEverything(TenantA).ApprovalTimeLimit);

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void An_approval_time_limit_is_longer_than_nothing(int minutes) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new GuardrailPolicy(TenantA, GuardrailRule.Approve, GuardrailRule.Approve, [], TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void A_held_action_awaits_approval_until_the_policys_time_limit_has_passed()
    {
        var policy = new GuardrailPolicy(
            TenantA, GuardrailRule.HoldForApproval, GuardrailRule.HoldForApproval, [], TimeSpan.FromMinutes(20));

        Assert.Equal(Nine.AddMinutes(20), Requested(policy).ApprovalDeadline);
    }

    [Theory]
    [InlineData(GuardrailRule.Approve)]
    [InlineData(GuardrailRule.Block)]
    public void An_action_the_policy_decided_itself_has_no_deadline(GuardrailRule rule) =>
        Assert.Null(Requested(new GuardrailPolicy(TenantA, rule, rule, [])).ApprovalDeadline);

    [Fact]
    public void A_held_action_nobody_decided_on_expires_and_announces_it()
    {
        var action = Held();

        var result = action.Expire(Ten);

        Assert.Equal((ApprovalResult.Expired, ResponseActionStatus.Expired), (result, action.Status));
        Assert.Equal(
            new ResponseActionExpired(action.Id, TenantA, action.IncidentId, action.Kind, Laptop, Ten),
            action.DomainEvents.Last());
    }

    [Fact]
    public void A_decision_after_the_expiry_leaves_the_action_expired()
    {
        var action = Held();
        action.Expire(Ten);
        var announced = action.DomainEvents.Count;

        Assert.Equal(ApprovalResult.NotAwaitingApproval, action.Approve(Alice, Ten.AddMinutes(1)));
        Assert.Equal(ApprovalResult.NotAwaitingApproval, action.Reject(Alice, Ten.AddMinutes(1)));
        Assert.Equal((ResponseActionStatus.Expired, announced), (action.Status, action.DomainEvents.Count));
    }

    [Fact]
    public void A_timeout_after_a_decision_changes_nothing()
    {
        var action = Held();
        action.Approve(Alice, Ten);
        var announced = action.DomainEvents.Count;

        Assert.Equal(ApprovalResult.NotAwaitingApproval, action.Expire(Ten.AddMinutes(1)));
        Assert.Equal((ResponseActionStatus.Approved, announced), (action.Status, action.DomainEvents.Count));
    }

    [Fact]
    public void Only_a_transition_that_is_taken_moves_the_version_on()
    {
        var decided = Held();
        var expired = Held();
        var before = decided.Version;

        decided.Reject(Alice, Ten);
        decided.Expire(Ten);
        expired.Expire(Ten);
        expired.Approve(Alice, Ten);

        Assert.Equal((before + 1, before + 1), (decided.Version, expired.Version));
    }

    private static ResponseAction Held() => Requested(GuardrailPolicy.HoldEverything(TenantA));

    private static ResponseAction Requested(GuardrailPolicy policy) =>
        ResponseAction.Request(ResponseActionId.New(), new IncidentId(Guid.CreateVersion7()), Laptop, policy, Nine);
}
