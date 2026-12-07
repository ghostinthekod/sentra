using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class IncidentDetailTests(AnalystApi api)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly Lookup SignIns = new("GetRecentSignIns", """{"days":30}""", "Zurich (41 times), Lagos (never)");
    private static readonly Lookup Past = new("GetPastIncidents", "{}", "No earlier incidents");

    [Fact]
    public async Task The_detail_shows_the_incidents_alerts_oldest_first_however_they_were_told()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-detail-alerts", "bob@contoso.example", Nine);
        var lagos = opened.Joined("Sign-in from Lagos", "medium", Nine.AddMinutes(-8));
        var zurich = opened.Joined("Sign-in from Zurich", "low", Nine.AddMinutes(-20));

        await api.TellAsync(opened, ct, opened, lagos, zurich);

        var detail = await api.DetailOnceAsync("tenant-detail-alerts", opened.IncidentId, shown => shown.Alerts.Count == 2, ct);
        Assert.Equal(
            [
                new DetailAlert(zurich.AlertId, "Sign-in from Zurich", "low", Nine.AddMinutes(-20)),
                new DetailAlert(lagos.AlertId, "Sign-in from Lagos", "medium", Nine.AddMinutes(-8)),
            ],
            detail.Alerts);
        Assert.Equal(("open", "bob@contoso.example"), (detail.Incident.State, detail.Incident.EntityId));
    }

    [Fact]
    public async Task The_detail_shows_the_verdict_with_confidence_reasons_the_trail_in_order_and_that_the_agent_decided()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-detail-trail", "bob@contoso.example", Nine);
        var triaged = opened.Triaged("suspicious", 0.6, Nine.AddMinutes(1)) with
        {
            Reasons = ["Never signed in from Lagos", "No earlier incidents"], Trail = [SignIns, Past], DecidedBy = "agent",
        };

        await api.TellAsync(opened, ct, opened, triaged);

        var detail = await api.DetailOnceAsync("tenant-detail-trail", opened.IncidentId, shown => shown.Incident.Verdict is not null, ct);
        Assert.Equal(("suspicious", 0.6, "agent"), (detail.Incident.Verdict, detail.Incident.Confidence, detail.DecidedBy));
        Assert.Equal(["Never signed in from Lagos", "No earlier incidents"], detail.Reasons);
        Assert.Equal([SignIns, Past], detail.Trail);
    }

    [Fact]
    public async Task An_incident_the_rules_decided_says_so_and_has_no_trail()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-detail-rules", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened, opened.Triaged("suspicious", 0.6, Nine.AddMinutes(1)) with { Trail = [], DecidedBy = "rules" });

        var detail = await api.DetailOnceAsync("tenant-detail-rules", opened.IncidentId, shown => shown.Incident.Verdict is not null, ct);
        Assert.Equal("rules", detail.DecidedBy);
        Assert.Empty(detail.Trail);
    }

    [Fact]
    public async Task A_verdict_announced_without_a_trail_or_who_decided_is_shown_without_them()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-detail-older", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened, opened.Triaged("benign", 0.9, Nine.AddMinutes(1)));

        var detail = await api.DetailOnceAsync("tenant-detail-older", opened.IncidentId, shown => shown.Incident.Verdict is not null, ct);
        Assert.Null(detail.DecidedBy);
        Assert.Empty(detail.Trail);
        Assert.Equal(["A reason"], detail.Reasons);
    }

    [Fact]
    public async Task A_later_triage_replaces_reasons_and_trail_also_when_the_verdict_is_the_same()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-detail-retriaged", "bob@contoso.example", Nine);
        var first = opened.Triaged("suspicious", 0.6, Nine.AddMinutes(1)) with { Reasons = ["First"], Trail = [SignIns], DecidedBy = "agent" };
        var second = opened.Triaged("suspicious", 0.6, Nine.AddMinutes(6)) with { Reasons = ["Second"], Trail = [Past], DecidedBy = "agent" };

        await api.TellAsync(opened, ct, opened, first, second);

        var detail = await api.DetailOnceAsync("tenant-detail-retriaged", opened.IncidentId, shown => shown.Reasons.Contains("Second"), ct);
        Assert.Equal(["Second"], detail.Reasons);
        Assert.Equal([Past], detail.Trail);
    }

    [Fact]
    public async Task An_alert_told_twice_is_shown_once_and_nothing_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-detail-twice", "bob@contoso.example", Nine);
        var first = opened.Joined("Sign-in from Zurich", "low", Nine.AddMinutes(-20));
        var last = opened.Joined("Sign-in from Lagos", "medium", Nine.AddMinutes(-8));

        // Messages about one entity are handled in order: once the last alert is shown, all before it have been handled.
        await api.TellAsync(opened, ct, opened, first, first, last);

        var detail = await api.DetailOnceAsync("tenant-detail-twice", opened.IncidentId, shown => shown.Alerts.Any(alert => alert.AlertId == last.AlertId), ct);
        Assert.Equal([first.AlertId, last.AlertId], detail.Alerts.Select(alert => alert.AlertId));
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-detail-twice", ct));
    }

    [Fact]
    public async Task An_alert_of_an_incident_whose_opening_was_never_seen_still_shows_the_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        var unseen = IncidentListApi.Opened("tenant-detail-late", "bob@contoso.example", Nine);
        var alert = unseen.Joined("Sign-in from Lagos", "medium", Nine.AddMinutes(-8));

        await api.TellAsync(unseen, ct, alert);

        var detail = await api.DetailOnceAsync("tenant-detail-late", unseen.IncidentId, _ => true, ct);
        Assert.Equal("open", detail.Incident.State);
        Assert.Equal([alert.AlertId], detail.Alerts.Select(shown => shown.AlertId));
    }

    [Fact]
    public async Task A_tenant_is_not_shown_another_tenants_incident_or_one_nobody_has()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-detail-owner", "bob@contoso.example", Nine);
        await api.TellAsync(opened, ct, opened);
        await api.DetailOnceAsync("tenant-detail-owner", opened.IncidentId, _ => true, ct);

        Assert.Null(await api.DetailAsync("tenant-detail-other", opened.IncidentId, ct));
        Assert.Null(await api.DetailAsync("tenant-detail-owner", Guid.CreateVersion7(), ct));
    }

    [Fact]
    public async Task Those_watching_the_tenant_are_told_when_an_alert_joins_an_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-detail-watched", "bob@contoso.example", Nine);
        await using var watcher = await api.WatchAsync("tenant-detail-watched", ct);

        await api.TellAsync(opened, ct, opened, opened.Joined("Sign-in from Lagos", "medium", Nine.AddMinutes(-8)));

        await api.DetailOnceAsync("tenant-detail-watched", opened.IncidentId, shown => shown.Alerts.Count == 1, ct);
        await watcher.ToldOnceAsync(_ => watcher.Told.Count(told => told.Id == opened.IncidentId) == 2, ct);
    }
}
