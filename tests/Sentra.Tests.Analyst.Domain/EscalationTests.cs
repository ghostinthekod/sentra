namespace Sentra.Tests.Analyst.Domain;

public sealed class EscalationTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Bob = new(EntityKind.User, "bob@tenant-a.example");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_escalation_opens_about_the_incidents_entity_with_the_verdicts_confidence_and_reasons()
    {
        var id = EscalationId.New();
        var incidentId = new IncidentId(Guid.CreateVersion7());

        var escalation = Escalation.Open(id, TenantA, incidentId, Bob, 0.6, ["No earlier sign-in from Nigeria"], Nine);

        Assert.Equal((id, TenantA, incidentId, Bob), (escalation.Id, escalation.TenantId, escalation.IncidentId, escalation.Entity));
        Assert.Equal((0.6, Nine, EscalationStatus.Open), (escalation.Confidence, escalation.EscalatedAt, escalation.Status));
        Assert.Equal(["No earlier sign-in from Nigeria"], escalation.Reasons);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void An_escalation_cannot_open_with_a_confidence_outside_0_to_1(double confidence)
    {
        Assert.ThrowsAny<ArgumentException>(
            () => Escalation.Open(EscalationId.New(), TenantA, new IncidentId(Guid.CreateVersion7()), Bob, confidence, ["A reason"], Nine));
    }

    [Fact]
    public void An_escalation_cannot_open_without_a_reason_for_the_analyst_to_start_from()
    {
        Assert.Throws<ArgumentException>(
            () => Escalation.Open(EscalationId.New(), TenantA, new IncidentId(Guid.CreateVersion7()), Bob, 0.6, [], Nine));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_tenant_and_an_entity_have_a_name(string blank)
    {
        Assert.Throws<ArgumentException>(() => new TenantId(blank));
        Assert.Throws<ArgumentException>(() => new Entity(EntityKind.Device, blank));
    }

    [Fact]
    public void A_tenant_id_and_an_entity_id_have_a_longest_length()
    {
        Assert.Throws<ArgumentException>(() => new TenantId(new string('x', TenantId.MaxLength + 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Entity(EntityKind.Device, new string('x', Entity.MaxIdLength + 1)));
        Assert.Equal(TenantId.MaxLength, new TenantId(new string('x', TenantId.MaxLength)).Value.Length);
        Assert.Equal(Entity.MaxIdLength, new Entity(EntityKind.Device, new string('x', Entity.MaxIdLength)).Id.Length);
    }

    [Theory]
    [InlineData("tenant-a", true)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    public void A_text_can_be_asked_whether_it_is_a_tenant_id(string text, bool expected)
    {
        Assert.Equal(expected, TenantId.IsValid(text));
    }

    [Fact]
    public void A_text_longer_than_a_tenant_id_may_be_is_not_one()
    {
        Assert.True(TenantId.IsValid(new string('x', TenantId.MaxLength)));
        Assert.False(TenantId.IsValid(new string('x', TenantId.MaxLength + 1)));
    }
}
