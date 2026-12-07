namespace Sentra.Tests.Analyst.Domain;

public sealed class HeldResponseActionTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Laptop = new(EntityKind.Device, "laptop-17");
    private static readonly AnalystId Alice = new("alice@sentra.example");
    private static readonly AnalystId Carol = new("carol@sentra.example");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ten = Nine.AddHours(1);

    [Fact]
    public void A_held_action_carries_what_the_analyst_needs_and_awaits_a_decision()
    {
        var id = new ResponseActionId(Guid.CreateVersion7());
        var incidentId = new IncidentId(Guid.CreateVersion7());

        var held = HeldResponseAction.Hold(id, TenantA, incidentId, ResponseActionKind.IsolateDevice, Laptop, "The policy holds it.", Nine, Ten);

        Assert.Equal(
            (id, TenantA, incidentId, ResponseActionKind.IsolateDevice, Laptop, "The policy holds it.", Nine, Ten),
            (held.Id, held.TenantId, held.IncidentId, held.Kind, held.Target, held.Reason, held.HeldAt, held.ApprovalDeadline));
        Assert.Equal((null, null, null), (held.Decision, held.DecidedBy, held.DecidedAt));
        Assert.Equal(HeldActionStatus.AwaitingApproval, held.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_held_action_says_why_it_is_held(string blank) =>
        Assert.Throws<ArgumentException>(() => AHeldAction(reason: blank));

    [Theory]
    [InlineData(ApprovalDecision.Approved)]
    [InlineData(ApprovalDecision.Rejected)]
    public void Deciding_records_the_decision_who_made_it_and_when(ApprovalDecision decision)
    {
        var held = AHeldAction();

        var result = held.Decide(decision, Alice, Ten);

        Assert.Equal(DecideResult.Decided, result);
        Assert.Equal((decision, Alice, Ten), (held.Decision, held.DecidedBy, held.DecidedAt));
    }

    [Fact]
    public void Deciding_raises_that_the_approval_was_decided()
    {
        var held = AHeldAction();

        held.Decide(ApprovalDecision.Rejected, Alice, Ten);

        Assert.Equal(
            new ApprovalDecided(held.Id, TenantA, Laptop, ApprovalDecision.Rejected, Alice, Ten),
            Assert.Single(held.DomainEvents));
    }

    [Fact]
    public void A_second_decision_is_refused_and_the_first_stands()
    {
        var held = AHeldAction();
        held.Decide(ApprovalDecision.Approved, Alice, Ten);

        var result = held.Decide(ApprovalDecision.Rejected, Carol, Ten.AddMinutes(1));

        Assert.Equal(DecideResult.AlreadyDecided, result);
        Assert.Equal((ApprovalDecision.Approved, Alice, Ten), (held.Decision, held.DecidedBy, held.DecidedAt));
        Assert.Single(held.DomainEvents);
    }

    [Fact]
    public void Only_a_decision_that_is_taken_moves_the_version_on()
    {
        var held = AHeldAction();
        var before = held.Version;

        held.Decide(ApprovalDecision.Approved, Alice, Ten);
        held.Decide(ApprovalDecision.Rejected, Carol, Ten);

        Assert.Equal(before + 1, held.Version);
    }

    [Theory]
    [InlineData(ApprovalDecision.Approved, HeldActionStatus.Approved)]
    [InlineData(ApprovalDecision.Rejected, HeldActionStatus.Rejected)]
    public void A_decided_action_has_the_status_of_its_decision(ApprovalDecision decision, HeldActionStatus status)
    {
        var held = AHeldAction();

        held.Decide(decision, Alice, Ten);

        Assert.Equal(status, held.Status);
    }

    [Fact]
    public void An_action_held_before_deadlines_were_announced_has_none() =>
        Assert.Null(HeldResponseAction.Hold(
            new ResponseActionId(Guid.CreateVersion7()), TenantA, new IncidentId(Guid.CreateVersion7()), ResponseActionKind.IsolateDevice, Laptop,
            "The policy holds it.", Nine, approvalDeadline: null).ApprovalDeadline);

    private static HeldResponseAction AHeldAction(string reason = "The policy holds it.") =>
        HeldResponseAction.Hold(
            new ResponseActionId(Guid.CreateVersion7()), TenantA, new IncidentId(Guid.CreateVersion7()), ResponseActionKind.IsolateDevice, Laptop,
            reason, Nine, Ten);
}
