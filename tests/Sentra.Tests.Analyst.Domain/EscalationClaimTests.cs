namespace Sentra.Tests.Analyst.Domain;

public sealed class EscalationClaimTests
{
    private static readonly AnalystId Alice = new("alice@sentra.example");
    private static readonly AnalystId Carol = new("carol@sentra.example");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ten = Nine.AddHours(1);

    [Fact]
    public void An_escalation_opens_claimed_by_nobody()
    {
        var escalation = AnEscalation();

        Assert.Null(escalation.ClaimedBy);
        Assert.Null(escalation.ClaimedAt);
    }

    [Fact]
    public void Claiming_sets_the_analyst_on_the_escalation()
    {
        var escalation = AnEscalation();

        var result = escalation.Claim(Alice, Ten);

        Assert.Equal(ClaimResult.Claimed, result);
        Assert.Equal((Alice, Ten, EscalationStatus.Open), (escalation.ClaimedBy, escalation.ClaimedAt, escalation.Status));
    }

    [Fact]
    public void A_second_claim_by_another_analyst_is_refused_and_the_first_analyst_keeps_the_escalation()
    {
        var escalation = AnEscalation();
        escalation.Claim(Alice, Ten);

        var result = escalation.Claim(Carol, Ten.AddMinutes(1));

        Assert.Equal(ClaimResult.ClaimedByAnother, result);
        Assert.Equal((Alice, Ten), (escalation.ClaimedBy, escalation.ClaimedAt));
    }

    [Fact]
    public void The_analyst_who_has_the_escalation_may_claim_it_again_and_nothing_changes()
    {
        var escalation = AnEscalation();
        escalation.Claim(Alice, Ten);
        var version = escalation.Version;

        var result = escalation.Claim(Alice, Ten.AddMinutes(1));

        Assert.Equal(ClaimResult.Claimed, result);
        Assert.Equal((Ten, version), (escalation.ClaimedAt, escalation.Version));
    }

    [Fact]
    public void A_closed_escalation_cannot_be_claimed()
    {
        var escalation = AnEscalation();
        escalation.Claim(Alice, Ten);
        escalation.Close(Alice, EscalationOutcome.FalsePositive, Ten.AddMinutes(5));

        Assert.Equal(ClaimResult.Closed, escalation.Claim(Carol, Ten.AddMinutes(6)));
        Assert.Equal(Alice, escalation.ClaimedBy);
    }

    [Fact]
    public void Every_change_moves_the_version_on()
    {
        var escalation = AnEscalation();
        var opened = escalation.Version;

        escalation.Claim(Alice, Ten);
        var claimed = escalation.Version;
        escalation.Close(Alice, EscalationOutcome.TruePositive, Ten.AddMinutes(5));

        Assert.True(opened < claimed && claimed < escalation.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void An_analyst_has_a_name(string blank)
    {
        Assert.False(AnalystId.IsValid(blank));
        Assert.Throws<ArgumentException>(() => new AnalystId(blank));
    }

    [Fact]
    public void An_analyst_id_has_a_longest_length()
    {
        Assert.True(AnalystId.IsValid(new string('x', AnalystId.MaxLength)));
        Assert.False(AnalystId.IsValid(new string('x', AnalystId.MaxLength + 1)));
        Assert.Throws<ArgumentException>(() => new AnalystId(new string('x', AnalystId.MaxLength + 1)));
    }

    internal static Escalation AnEscalation() =>
        Escalation.Open(
            EscalationId.New(), new TenantId("tenant-a"), new IncidentId(Guid.CreateVersion7()),
            new Entity(EntityKind.User, "bob@tenant-a.example"), 0.6, ["No earlier sign-in from Nigeria"], Nine);
}
