namespace Sentra.Tests.Analyst.Domain;

public sealed class IncidentTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Bob = new(EntityKind.User, "bob@contoso.example");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_opened_incident_has_no_verdict_and_is_not_resolved()
    {
        var id = new IncidentId(Guid.CreateVersion7());

        var incident = Incident.Open(id, TenantA, Bob, Nine);

        Assert.Equal((id, TenantA, Bob, Nine, Nine), (incident.Id, incident.TenantId, incident.Entity, incident.OpenedAt, incident.ChangedAt));
        Assert.Null(incident.Verdict);
        Assert.Null(incident.Confidence);
        Assert.Null(incident.AutoResolvedAt);
    }

    [Fact]
    public void A_triage_is_recorded_with_verdict_confidence_reasons_trail_and_who_decided()
    {
        var incident = Opened();
        var triage = Triaged(Verdict.Suspicious, 0.6, Nine.AddMinutes(1)) with { Reasons = ["New country"], Trail = [SignIns], DecidedBy = TriageDecider.Agent };

        var changed = incident.RecordTriage(triage);

        Assert.True(changed);
        Assert.Equal((Verdict.Suspicious, 0.6, Nine.AddMinutes(1)), (incident.Verdict, incident.Confidence, incident.ChangedAt));
        Assert.Equal((TriageDecider.Agent, Nine.AddMinutes(1)), (incident.DecidedBy, incident.TriagedAt));
        Assert.Equal(["New country"], incident.Reasons);
        Assert.Equal([SignIns], incident.Trail);
    }

    [Fact]
    public void A_later_triage_replaces_the_earlier_one_as_a_whole()
    {
        var incident = Opened();
        incident.RecordTriage(Triaged(Verdict.Suspicious, 0.6, Nine.AddMinutes(1)) with { Reasons = ["First"], Trail = [SignIns], DecidedBy = TriageDecider.Agent });

        var changed = incident.RecordTriage(Triaged(Verdict.Suspicious, 0.6, Nine.AddMinutes(3)) with { Reasons = ["Second"], DecidedBy = TriageDecider.Rules });

        Assert.True(changed);
        Assert.Equal((TriageDecider.Rules, Nine.AddMinutes(3)), (incident.DecidedBy, incident.ChangedAt));
        Assert.Equal(["Second"], incident.Reasons);
        Assert.Empty(incident.Trail);
    }

    [Fact]
    public void The_same_triage_told_again_changes_nothing()
    {
        var incident = Opened();
        incident.RecordTriage(Triaged(Verdict.Benign, 0.9, Nine.AddMinutes(1)) with { Reasons = ["First"] });

        var changed = incident.RecordTriage(Triaged(Verdict.Malicious, 0.5, Nine.AddMinutes(1)) with { Reasons = ["Told again"] });

        Assert.False(changed);
        Assert.Equal((Verdict.Benign, Nine.AddMinutes(1)), (incident.Verdict, incident.ChangedAt));
        Assert.Equal(["First"], incident.Reasons);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void A_confidence_runs_from_zero_to_one(double confidence) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Triaged(Verdict.Benign, confidence, Nine));

    [Fact]
    public void An_incident_holds_its_alerts_oldest_first_however_they_are_told()
    {
        var incident = Opened();
        var later = new IncidentAlert(Guid.CreateVersion7(), "Sign-in from Lagos", "medium", Nine.AddMinutes(-8));
        var earlier = new IncidentAlert(Guid.CreateVersion7(), "Sign-in from Zurich", "low", Nine.AddMinutes(-20));

        var added = (incident.AddAlert(later), incident.AddAlert(earlier));

        Assert.Equal((true, true), added);
        Assert.Equal([earlier, later], incident.Alerts);
        Assert.Equal(Nine, incident.ChangedAt);
    }

    [Fact]
    public void An_alert_told_twice_is_held_once()
    {
        var incident = Opened();
        var alert = new IncidentAlert(Guid.CreateVersion7(), "Sign-in from Lagos", "medium", Nine);
        incident.AddAlert(alert);

        var addedAgain = incident.AddAlert(alert with { Title = "Told again" });

        Assert.False(addedAgain);
        Assert.Equal([alert], incident.Alerts);
    }

    [Fact]
    public void An_incident_is_auto_resolved_once()
    {
        var incident = Opened();

        var first = incident.MarkAutoResolved(Nine.AddMinutes(2));
        var again = incident.MarkAutoResolved(Nine.AddMinutes(9));

        Assert.Equal((true, false), (first, again));
        Assert.Equal((Nine.AddMinutes(2), Nine.AddMinutes(2)), (incident.AutoResolvedAt, incident.ChangedAt));
    }

    private static readonly Lookup SignIns = new("GetRecentSignIns", "{}", "Zurich, Lagos");

    private static Triage Triaged(Verdict verdict, double confidence, DateTimeOffset at) => new(verdict, confidence, ["A reason"], [], null, at);

    private static Incident Opened() => Incident.Open(new IncidentId(Guid.CreateVersion7()), TenantA, Bob, Nine);
}
