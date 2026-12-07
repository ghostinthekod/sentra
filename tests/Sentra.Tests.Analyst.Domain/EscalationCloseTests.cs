namespace Sentra.Tests.Analyst.Domain;

public sealed class EscalationCloseTests
{
    private static readonly AnalystId Alice = new("alice@sentra.example");
    private static readonly AnalystId Carol = new("carol@sentra.example");
    private static readonly DateTimeOffset Ten = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Closing_records_the_outcome_and_when_it_was_given()
    {
        var escalation = EscalationClaimTests.AnEscalation();
        escalation.Claim(Alice, Ten);

        var result = escalation.Close(Alice, EscalationOutcome.TruePositive, Ten.AddMinutes(30));

        Assert.Equal(CloseResult.Closed, result);
        Assert.Equal(
            (EscalationStatus.Closed, EscalationOutcome.TruePositive, Ten.AddMinutes(30)),
            (escalation.Status, escalation.Outcome, escalation.ClosedAt));
    }

    [Fact]
    public void Closing_raises_that_the_escalation_was_closed()
    {
        var escalation = EscalationClaimTests.AnEscalation();
        escalation.Claim(Alice, Ten);

        escalation.Close(Alice, EscalationOutcome.FalsePositive, Ten.AddMinutes(30));

        var closed = Assert.IsType<EscalationClosed>(Assert.Single(escalation.DomainEvents));
        Assert.Equal(
            new EscalationClosed(
                escalation.Id, escalation.TenantId, escalation.IncidentId, escalation.Entity, EscalationOutcome.FalsePositive, Alice,
                Ten.AddMinutes(30)),
            closed);
    }

    [Fact]
    public void An_escalation_nobody_claimed_cannot_be_closed()
    {
        var escalation = EscalationClaimTests.AnEscalation();

        var result = escalation.Close(Alice, EscalationOutcome.TruePositive, Ten);

        Assert.Equal(CloseResult.NotClaimedByThisAnalyst, result);
        Assert.Equal((EscalationStatus.Open, null), (escalation.Status, escalation.Outcome));
        Assert.Empty(escalation.DomainEvents);
    }

    [Fact]
    public void Only_the_analyst_who_claimed_the_escalation_closes_it()
    {
        var escalation = EscalationClaimTests.AnEscalation();
        escalation.Claim(Alice, Ten);

        var result = escalation.Close(Carol, EscalationOutcome.TruePositive, Ten.AddMinutes(1));

        Assert.Equal(CloseResult.NotClaimedByThisAnalyst, result);
        Assert.Equal(EscalationStatus.Open, escalation.Status);
    }

    [Fact]
    public void A_closed_escalation_keeps_its_first_outcome()
    {
        var escalation = EscalationClaimTests.AnEscalation();
        escalation.Claim(Alice, Ten);
        escalation.Close(Alice, EscalationOutcome.TruePositive, Ten.AddMinutes(1));

        var result = escalation.Close(Alice, EscalationOutcome.FalsePositive, Ten.AddMinutes(2));

        Assert.Equal(CloseResult.AlreadyClosed, result);
        Assert.Equal((EscalationOutcome.TruePositive, Ten.AddMinutes(1)), (escalation.Outcome, escalation.ClosedAt));
        Assert.Single(escalation.DomainEvents);
    }
}
