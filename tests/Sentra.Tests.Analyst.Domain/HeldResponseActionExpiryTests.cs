namespace Sentra.Tests.Analyst.Domain;

public sealed class HeldResponseActionExpiryTests
{
    private static readonly AnalystId Alice = new("alice@sentra.example");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ten = Nine.AddHours(1);
    private static readonly DateTimeOffset Eleven = Nine.AddHours(2);

    [Fact]
    public void Expiring_records_when_the_action_expired()
    {
        var held = AHeldAction();

        var expired = held.Expire(Ten);

        Assert.True(expired);
        Assert.Equal((Ten, HeldActionStatus.Expired), (held.ExpiredAt, held.Status));
        Assert.Equal(1, held.Version);
    }

    [Fact]
    public void An_action_expires_once()
    {
        var held = AHeldAction();
        held.Expire(Ten);

        var expiredAgain = held.Expire(Eleven);

        Assert.False(expiredAgain);
        Assert.Equal(Ten, held.ExpiredAt);
        Assert.Equal(1, held.Version);
    }

    [Fact]
    public void A_decision_on_an_expired_action_is_refused_and_announces_nothing()
    {
        var held = AHeldAction();
        held.Expire(Ten);

        var result = held.Decide(ApprovalDecision.Approved, Alice, Eleven);

        Assert.Equal(DecideResult.Expired, result);
        Assert.Equal((null, null, null), (held.Decision, held.DecidedBy, held.DecidedAt));
        Assert.Empty(held.DomainEvents);
    }

    [Fact]
    public void An_action_the_response_module_expired_is_expired_even_when_an_analyst_had_decided_here()
    {
        // The analyst's decision reached the Response module after its timeout, which stands there.
        var held = AHeldAction();
        held.Decide(ApprovalDecision.Approved, Alice, Ten);

        var expired = held.Expire(Eleven);

        Assert.True(expired);
        Assert.Equal(HeldActionStatus.Expired, held.Status);
        Assert.Equal(DecideResult.Expired, held.Decide(ApprovalDecision.Rejected, Alice, Eleven));
    }

    private static HeldResponseAction AHeldAction() =>
        HeldResponseAction.Hold(
            new ResponseActionId(Guid.CreateVersion7()), new TenantId("tenant-a"), new IncidentId(Guid.CreateVersion7()),
            ResponseActionKind.IsolateDevice, new Entity(EntityKind.Device, "laptop-17"), "The policy holds it.", Nine, Ten);
}
