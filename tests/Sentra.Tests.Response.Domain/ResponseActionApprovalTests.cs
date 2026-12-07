namespace Sentra.Tests.Response.Domain;

public sealed class ResponseActionApprovalTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Laptop = new(EntityKind.Device, "laptop-17");
    private static readonly AnalystId Alice = new("alice");
    private static readonly AnalystId Carol = new("carol");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ten = Nine.AddHours(1);

    [Fact]
    public void An_analysts_approval_makes_a_held_action_approved_and_announces_it()
    {
        var action = Held();

        var result = action.Approve(Alice, Ten);

        Assert.Equal((ApprovalResult.Decided, ResponseActionStatus.Approved), (result, action.Status));
        Assert.Equal(
            new ResponseActionApproved(action.Id, TenantA, action.IncidentId, action.Kind, Laptop, "Approved by analyst alice.", Ten, Alice),
            action.DomainEvents.Last());
    }

    [Fact]
    public void An_analysts_rejection_makes_a_held_action_blocked_and_announces_it()
    {
        var action = Held();

        var result = action.Reject(Alice, Ten);

        Assert.Equal((ApprovalResult.Decided, ResponseActionStatus.Blocked), (result, action.Status));
        Assert.Equal(
            new ResponseActionBlocked(action.Id, TenantA, action.IncidentId, action.Kind, Laptop, "Rejected by analyst alice.", Ten, Alice),
            action.DomainEvents.Last());
    }

    [Fact]
    public void A_second_decision_on_the_same_action_changes_nothing()
    {
        var action = Held();
        action.Approve(Alice, Ten);
        var announced = action.DomainEvents.Count;

        var rejected = action.Reject(Carol, Ten.AddMinutes(1));
        var approvedAgain = action.Approve(Carol, Ten.AddMinutes(2));

        Assert.Equal((ApprovalResult.NotAwaitingApproval, ApprovalResult.NotAwaitingApproval), (rejected, approvedAgain));
        Assert.Equal((ResponseActionStatus.Approved, announced), (action.Status, action.DomainEvents.Count));
    }

    [Theory]
    [InlineData(GuardrailRule.Approve, ResponseActionStatus.Approved)]
    [InlineData(GuardrailRule.Block, ResponseActionStatus.Blocked)]
    public void An_action_the_policy_decided_itself_is_not_an_analysts_to_decide(GuardrailRule rule, ResponseActionStatus decided)
    {
        var action = Requested(new GuardrailPolicy(TenantA, isolateDevice: rule, disableUser: rule, protectedEntities: []));

        Assert.Equal(ApprovalResult.NotAwaitingApproval, action.Reject(Alice, Ten));
        Assert.Equal(ApprovalResult.NotAwaitingApproval, action.Approve(Alice, Ten));
        Assert.Equal(decided, action.Status);
        Assert.Single(action.DomainEvents);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void An_analyst_id_is_not_blank(string blank) => Assert.Throws<ArgumentException>(() => new AnalystId(blank));

    [Fact]
    public void An_analyst_id_has_at_most_200_characters() =>
        Assert.Throws<ArgumentException>(() => new AnalystId(new string('a', AnalystId.MaxLength + 1)));

    private static ResponseAction Held() => Requested(GuardrailPolicy.HoldEverything(TenantA));

    private static ResponseAction Requested(GuardrailPolicy policy) =>
        ResponseAction.Request(ResponseActionId.New(), new IncidentId(Guid.CreateVersion7()), Laptop, policy, Nine);
}
