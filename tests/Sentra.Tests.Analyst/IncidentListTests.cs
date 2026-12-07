using System.Net;
using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class IncidentListTests(AnalystApi api)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_opened_incident_appears_in_its_tenants_incident_list_as_open()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-incidents", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened);

        var listed = await api.IncidentOnceAsync("tenant-incidents", opened.IncidentId, _ => true, ct);
        Assert.Equal(
            new ListedIncident(opened.IncidentId, "user", "bob@contoso.example", "open", null, null, null, Nine, Nine),
            listed);
    }

    [Fact]
    public async Task A_benign_incident_that_was_auto_resolved_is_listed_with_its_verdict_as_auto_resolved()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-benign", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened, opened.Triaged("benign", 0.9, Nine.AddMinutes(1)), opened.AutoResolved(Nine.AddMinutes(2)));

        var listed = await api.IncidentOnceAsync("tenant-benign", opened.IncidentId, incident => incident.State == "auto-resolved", ct);
        Assert.Equal(("benign", 0.9, Nine, Nine.AddMinutes(2)), (listed.Verdict, listed.Confidence, listed.OpenedAt, listed.ChangedAt));
    }

    [Fact]
    public async Task A_malicious_incident_stays_open_and_shows_its_verdict()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-malicious", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened, opened.Triaged("malicious", 0.97, Nine.AddMinutes(1)));

        var listed = await api.IncidentOnceAsync("tenant-malicious", opened.IncidentId, incident => incident.Verdict is not null, ct);
        Assert.Equal(("open", "malicious", 0.97), (listed.State, listed.Verdict, listed.Confidence));
    }

    [Fact]
    public async Task An_escalated_incident_is_listed_as_escalated_and_as_closed_with_the_outcome_once_an_analyst_closed_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-escalates", "bob@contoso.example", Nine);
        await api.TellAsync(
            opened, ct, opened, opened.Triaged("suspicious", 0.6, Nine.AddMinutes(1)), opened.Escalated(Nine.AddMinutes(1)));

        var escalated = await api.IncidentOnceAsync("tenant-escalates", opened.IncidentId, incident => incident.State == "escalated", ct);
        Assert.Equal(("suspicious", null, Nine.AddMinutes(1)), (escalated.Verdict, escalated.Outcome, escalated.ChangedAt));

        var escalation = Assert.Single(await api.OpenEscalationsAsync("tenant-escalates", ct));
        await api.ClaimAsync("tenant-escalates", escalation.Id, "alice", ct);
        await api.CloseAsync("tenant-escalates", escalation.Id, "alice", "true-positive", ct);

        var closed = await api.IncidentOnceAsync("tenant-escalates", opened.IncidentId, incident => incident.State == "closed", ct);
        Assert.Equal("true-positive", closed.Outcome);
        Assert.True(closed.ChangedAt > Nine.AddMinutes(1));
    }

    [Fact]
    public async Task A_verdict_about_an_incident_whose_opening_was_never_seen_still_lists_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var unseen = IncidentListApi.Opened("tenant-joins-late", "bob@contoso.example", Nine);

        await api.TellAsync(unseen, ct, unseen.Triaged("suspicious", 0.6, Nine.AddMinutes(4)));

        var listed = await api.IncidentOnceAsync("tenant-joins-late", unseen.IncidentId, _ => true, ct);
        Assert.Equal(("open", "suspicious", Nine.AddMinutes(4)), (listed.State, listed.Verdict, listed.OpenedAt));
    }

    [Fact]
    public async Task An_incident_is_listed_and_nothing_is_set_aside_when_the_browsers_cannot_be_told()
    {
        var ct = TestContext.Current.CancellationToken;
        api.Unreachable.NobodyHears("tenant-nobody-hears");
        var opened = IncidentListApi.Opened("tenant-nobody-hears", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened, opened.Triaged("suspicious", 0.6, Nine.AddMinutes(1)));

        var listed = await api.IncidentOnceAsync("tenant-nobody-hears", opened.IncidentId, incident => incident.Verdict is not null, ct);
        Assert.Equal("suspicious", listed.Verdict);
        Assert.Equal(2, api.Unreachable.TimesTried("tenant-nobody-hears"));
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-nobody-hears", ct));
    }

    [Fact]
    public async Task The_list_is_the_hundred_newest_incidents_of_the_tenant()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = Enumerable.Range(0, 101)
            .Select(minute => IncidentListApi.Opened("tenant-many-incidents", "bob@contoso.example", Nine.AddMinutes(minute)))
            .ToList();

        // Messages about one entity are handled in order: once the newest incident is listed, all before it have been handled.
        await api.TellAsync(opened[0], ct, [.. opened]);

        await api.IncidentOnceAsync("tenant-many-incidents", opened[^1].IncidentId, _ => true, ct);
        var listed = await api.IncidentsAsync("tenant-many-incidents", ct);
        Assert.Equal(opened.Skip(1).Reverse().Select(incident => incident.IncidentId), listed.Select(incident => incident.Id));
    }

    [Fact]
    public async Task Facts_told_twice_list_the_incident_once_and_nothing_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-incident-twice", "bob@contoso.example", Nine);
        var triaged = opened.Triaged("benign", 0.9, Nine.AddMinutes(1));
        var later = IncidentListApi.Opened("tenant-incident-twice", "bob@contoso.example", Nine.AddMinutes(40));

        // Messages about one entity are handled in order: once the later incident is listed, all before it have been handled.
        await api.TellAsync(opened, ct, opened, opened, triaged, triaged, later);

        await api.IncidentOnceAsync("tenant-incident-twice", later.IncidentId, _ => true, ct);
        var listed = await api.IncidentsAsync("tenant-incident-twice", ct);
        Assert.Equal(2, listed.Count);
        Assert.Equal(Nine.AddMinutes(1), listed.Single(incident => incident.Id == opened.IncidentId).ChangedAt);
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-incident-twice", ct));
    }

    [Fact]
    public async Task Incidents_are_listed_newest_first()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = IncidentListApi.Opened("tenant-incident-order", "alice@contoso.example", Nine);
        var third = IncidentListApi.Opened("tenant-incident-order", "bob@contoso.example", Nine.AddMinutes(20));
        var second = IncidentListApi.Opened("tenant-incident-order", "carol@contoso.example", Nine.AddMinutes(10));
        await api.TellAsync(first, ct, first);
        await api.TellAsync(third, ct, third);
        await api.TellAsync(second, ct, second);
        await api.IncidentOnceAsync("tenant-incident-order", first.IncidentId, _ => true, ct);
        await api.IncidentOnceAsync("tenant-incident-order", second.IncidentId, _ => true, ct);
        await api.IncidentOnceAsync("tenant-incident-order", third.IncidentId, _ => true, ct);

        var listed = await api.IncidentsAsync("tenant-incident-order", ct);

        Assert.Equal([third.IncidentId, second.IncidentId, first.IncidentId], listed.Select(incident => incident.Id));
    }

    [Fact]
    public async Task An_incident_of_one_tenant_never_appears_in_another_tenants_list()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-with-incident", "bob@contoso.example", Nine);
        await api.TellAsync(opened, ct, opened);
        await api.IncidentOnceAsync("tenant-with-incident", opened.IncidentId, _ => true, ct);

        Assert.Empty(await api.IncidentsAsync("tenant-without-incident", ct));
    }

    [Fact]
    public async Task A_tenant_id_that_is_too_long_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;

        using var response = await api.Client.GetAsync(new Uri($"/tenants/{new string('t', 101)}/incidents", UriKind.Relative), ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_verdict_the_contract_does_not_know_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var opened = IncidentListApi.Opened("tenant-odd-verdict", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened, opened.Triaged("unsure", 0.5, Nine.AddMinutes(1)));

        await api.DeadLettersOnceAsync("tenant-odd-verdict", expected: 1, ct);
        Assert.Null((await api.IncidentOnceAsync("tenant-odd-verdict", opened.IncidentId, _ => true, ct)).Verdict);
    }
}
