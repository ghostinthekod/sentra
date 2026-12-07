namespace Sentra.Tests.Incidents.Domain;

public sealed class IncidentTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Alice = new(EntityKind.User, "alice@tenant-a.example");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    [Fact]
    public void The_first_alert_opens_an_incident_about_its_entity_and_announces_it()
    {
        var id = IncidentId.New();
        var first = AlertReceivedAt(Nine);

        var incident = Incident.Open(id, TenantA, Alice, first, Window);

        Assert.Equal(id, incident.Id);
        Assert.Equal(TenantA, incident.TenantId);
        Assert.Equal(Alice, incident.Entity);
        Assert.Equal(Nine, incident.OpenedAt);
        Assert.Equal(Nine + Window, incident.WindowEndsAt);
        Assert.Equal([first], incident.Alerts);
        Assert.Equal(
            [new IncidentOpened(id, TenantA, Alice, first.AlertId, Nine, Nine + Window), new AlertJoinedIncident(id, TenantA, first.AlertId, 1)],
            incident.DomainEvents);
    }

    [Fact]
    public void An_incident_remembers_who_decided_its_latest_verdict()
    {
        var incident = Incident.Open(IncidentId.New(), TenantA, Alice, AlertReceivedAt(Nine), Window);
        Assert.Null(incident.DecidedBy);

        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["First"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));
        incident.TryAdd(AlertReceivedAt(Nine.AddMinutes(5)));
        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["Second"]), [], TriageDecider.Rules, alertCount: 2, Nine.AddMinutes(6));

        Assert.Equal(TriageDecider.Rules, incident.DecidedBy);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void An_incident_cannot_open_with_a_window_that_has_no_length(int minutes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Incident.Open(IncidentId.New(), TenantA, Alice, AlertReceivedAt(Nine), TimeSpan.FromMinutes(minutes)));
    }

    [Fact]
    public void An_alert_received_inside_the_window_joins_the_incident()
    {
        var incident = OpenedAt(Nine);
        var later = AlertReceivedAt(Nine + Window - TimeSpan.FromSeconds(1));

        var taken = incident.TryAdd(later);

        Assert.True(taken);
        Assert.Equal(2, incident.Alerts.Count);
        Assert.Contains(later, incident.Alerts);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    public void An_alert_received_when_the_window_has_ended_is_not_taken(int minutesAfterTheWindow)
    {
        var incident = OpenedAt(Nine);

        var taken = incident.TryAdd(AlertReceivedAt(Nine + Window + TimeSpan.FromMinutes(minutesAfterTheWindow)));

        Assert.False(taken);
        Assert.Single(incident.Alerts);
    }

    [Fact]
    public void An_alert_received_before_the_incident_opened_is_not_taken()
    {
        var incident = OpenedAt(Nine);

        var taken = incident.TryAdd(AlertReceivedAt(Nine.AddSeconds(-1)));

        Assert.False(taken);
        Assert.Single(incident.Alerts);
    }

    [Fact]
    public void An_alert_the_incident_already_holds_is_taken_without_being_added_again()
    {
        var first = AlertReceivedAt(Nine);
        var incident = Incident.Open(IncidentId.New(), TenantA, Alice, first, Window);

        var taken = incident.TryAdd(first with { ReceivedAt = Nine + Window + Window });

        Assert.True(taken);
        Assert.Single(incident.Alerts);
    }

    [Fact]
    public void An_alert_that_joins_is_announced_with_the_number_of_alerts_the_incident_then_holds()
    {
        var incident = OpenedAt(Nine);
        var later = AlertReceivedAt(Nine.AddMinutes(1));

        incident.TryAdd(later);

        Assert.Contains(new AlertJoinedIncident(incident.Id, incident.TenantId, later.AlertId, 2), incident.DomainEvents);
    }

    [Theory]
    [InlineData(VerdictKind.Suspicious)]
    [InlineData(VerdictKind.Malicious)]
    public void A_verdict_that_is_not_benign_is_recorded_and_announced_and_leaves_the_incident_open(VerdictKind kind)
    {
        var incident = OpenedAt(Nine);
        var verdict = new Verdict(kind, 0.6, ["A medium-severity alert"]);

        var recorded = incident.TryRecordVerdict(verdict, [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        Assert.True(recorded);
        Assert.Equal(verdict, incident.Verdict);
        Assert.Equal(IncidentStatus.Open, incident.Status);
        Assert.Contains(new IncidentTriaged(incident.Id, incident.TenantId, incident.Entity, verdict, Nine.AddMinutes(1)), incident.DomainEvents);
        Assert.DoesNotContain(incident.DomainEvents, raised => raised is IncidentAutoResolved);
    }

    [Fact]
    public void A_benign_verdict_resolves_the_incident_and_announces_it()
    {
        var incident = OpenedAt(Nine);
        var benign = new Verdict(VerdictKind.Benign, 0.8, ["Only low-severity alerts"]);

        incident.TryRecordVerdict(benign, [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        Assert.Equal(IncidentStatus.Resolved, incident.Status);
        Assert.Contains(new IncidentTriaged(incident.Id, incident.TenantId, incident.Entity, benign, Nine.AddMinutes(1)), incident.DomainEvents);
        Assert.Contains(new IncidentAutoResolved(incident.Id, incident.TenantId, incident.Entity, Nine.AddMinutes(1)), incident.DomainEvents);
    }

    [Fact]
    public void A_verdict_for_fewer_alerts_than_the_incident_holds_is_refused()
    {
        var incident = OpenedAt(Nine);
        incident.TryAdd(AlertReceivedAt(Nine.AddMinutes(1)));

        var recorded = incident.TryRecordVerdict(new Verdict(VerdictKind.Malicious, 0.9, ["Stale"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(2));

        Assert.False(recorded);
        Assert.Null(incident.Verdict);
    }

    [Fact]
    public void A_verdict_for_alerts_already_triaged_is_refused()
    {
        var incident = OpenedAt(Nine);
        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["First"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        var recordedAgain = incident.TryRecordVerdict(new Verdict(VerdictKind.Malicious, 0.9, ["Again"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(2));

        Assert.False(recordedAgain);
        Assert.False(incident.AwaitsTriageOf(1));
        Assert.Equal(VerdictKind.Suspicious, incident.Verdict?.Kind);
        Assert.Single(incident.DomainEvents, raised => raised is IncidentTriaged);
    }

    [Fact]
    public void An_incident_with_a_verdict_that_is_not_benign_takes_a_later_alert_and_awaits_triage_again()
    {
        var incident = OpenedAt(Nine);
        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["First"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        var taken = incident.TryAdd(AlertReceivedAt(Nine.AddMinutes(2)));

        Assert.True(taken);
        Assert.True(incident.AwaitsTriageOf(2));
        Assert.True(incident.TryRecordVerdict(new Verdict(VerdictKind.Malicious, 0.9, ["Second"]), [], TriageDecider.Agent, alertCount: 2, Nine.AddMinutes(3)));
        Assert.Equal(VerdictKind.Malicious, incident.Verdict?.Kind);
    }

    [Fact]
    public void Every_change_moves_the_version_on_and_a_refused_change_does_not()
    {
        var incident = OpenedAt(Nine);
        var opened = incident.Version;

        incident.TryAdd(AlertReceivedAt(Nine.AddMinutes(1)));
        var afterAlert = incident.Version;
        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["A reason"]), [], TriageDecider.Agent, alertCount: 2, Nine.AddMinutes(2));
        var afterVerdict = incident.Version;
        incident.TryAdd(AlertReceivedAt(Nine + Window));

        Assert.Equal((opened + 1, opened + 2, opened + 2), (afterAlert, afterVerdict, incident.Version));
    }

    [Fact]
    public void A_resolved_incident_takes_no_alert_and_no_verdict()
    {
        var incident = OpenedAt(Nine);
        incident.TryRecordVerdict(new Verdict(VerdictKind.Benign, 0.8, ["Only low-severity alerts"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        var taken = incident.TryAdd(AlertReceivedAt(Nine.AddMinutes(2)));
        var recorded = incident.TryRecordVerdict(new Verdict(VerdictKind.Malicious, 0.9, ["Late"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(3));

        Assert.False(taken);
        Assert.False(recorded);
        Assert.Equal(VerdictKind.Benign, incident.Verdict?.Kind);
    }

    [Fact]
    public void A_resolved_incident_given_an_alert_it_already_holds_reports_it_taken_and_changes_nothing()
    {
        var first = AlertReceivedAt(Nine);
        var incident = Incident.Open(IncidentId.New(), TenantA, Alice, first, Window);
        incident.TryRecordVerdict(new Verdict(VerdictKind.Benign, 0.8, ["Only low-severity alerts"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));
        var (version, events) = (incident.Version, incident.DomainEvents.Count);

        var taken = incident.TryAdd(first);

        Assert.True(taken);
        Assert.Single(incident.Alerts);
        Assert.Equal((version, events), (incident.Version, incident.DomainEvents.Count));
    }

    [Fact]
    public void An_incident_awaits_triage_of_exactly_the_alerts_it_holds_while_it_is_open()
    {
        var incident = OpenedAt(Nine);

        Assert.True(incident.AwaitsTriageOf(1));
        Assert.False(incident.AwaitsTriageOf(2));
    }

    [Fact]
    public void The_trail_of_the_agent_is_recorded_with_its_verdict()
    {
        var incident = OpenedAt(Nine);
        var lookup = new Lookup("GetRecentSignIns", """{"userId":"alice@tenant-a.example"}""", "[]");

        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["No history"]), [lookup], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        Assert.Equal([lookup], incident.Trail);
    }

    [Fact]
    public void A_new_verdict_replaces_the_trail_of_the_one_before()
    {
        var incident = OpenedAt(Nine);
        var first = new Lookup("GetRecentSignIns", "{}", "first");
        var second = new Lookup("GetRecentSignIns", "{}", "second");
        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["First"]), [first], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));
        incident.TryAdd(AlertReceivedAt(Nine.AddMinutes(2)));

        incident.TryRecordVerdict(new Verdict(VerdictKind.Malicious, 0.9, ["Second"]), [second], TriageDecider.Agent, alertCount: 2, Nine.AddMinutes(3));

        Assert.Equal([second], incident.Trail);
    }

    [Fact]
    public void A_verdict_that_is_refused_leaves_the_trail_as_it_was()
    {
        var incident = OpenedAt(Nine);
        var kept = new Lookup("GetRecentSignIns", "{}", "kept");
        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["First"]), [kept], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        var recorded = incident.TryRecordVerdict(
            new Verdict(VerdictKind.Malicious, 0.9, ["Again"]), [new Lookup("GetRecentSignIns", "{}", "late")], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(2));

        Assert.False(recorded);
        Assert.Equal([kept], incident.Trail);
    }

    [Fact]
    public void A_verdict_recorded_without_tool_calls_has_an_empty_trail()
    {
        var incident = OpenedAt(Nine);

        incident.TryRecordVerdict(new Verdict(VerdictKind.Suspicious, 0.6, ["A reason"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        Assert.Empty(incident.Trail);
    }

    [Fact]
    public void The_first_occurrence_is_the_earliest_moment_any_of_its_alerts_occurred()
    {
        var incident = OpenedAt(Nine);
        var occurredEarlier = new IncidentAlert(
            new AlertId(Guid.CreateVersion7()), "Arrived late", Severity.Low, Nine.AddMinutes(-30), Nine.AddMinutes(5));
        incident.TryAdd(occurredEarlier);

        Assert.Equal(Nine.AddMinutes(-30), incident.FirstOccurrence);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void A_tool_call_names_its_tool(string tool)
    {
        Assert.Throws<ArgumentException>(() => new Lookup(tool, "{}", "[]"));
    }

    private static Incident OpenedAt(DateTimeOffset receivedAt) =>
        Incident.Open(IncidentId.New(), TenantA, Alice, AlertReceivedAt(receivedAt), Window);

    private static IncidentAlert AlertReceivedAt(DateTimeOffset receivedAt) =>
        new(new AlertId(Guid.CreateVersion7()), "Many failed sign-ins", Severity.Medium, receivedAt.AddMinutes(-2), receivedAt);
}
