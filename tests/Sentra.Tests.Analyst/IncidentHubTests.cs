using Microsoft.AspNetCore.SignalR;
using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class IncidentHubTests(AnalystApi api)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_browser_watching_a_tenant_is_told_when_an_incident_opens_and_when_it_gets_a_verdict()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchAsync("tenant-live", ct);
        var opened = IncidentListApi.Opened("tenant-live", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened);
        var (openedAs, told) = await watcher.ToldAsOnceAsync((_, incident) => incident.Id == opened.IncidentId, ct);
        Assert.Equal("IncidentOpened", openedAs);
        Assert.Equal(new ListedIncident(opened.IncidentId, "user", "bob@contoso.example", "open", null, null, null, Nine, Nine), told);

        await api.TellAsync(opened, ct, opened.Triaged("malicious", 0.97, Nine.AddMinutes(1)));
        var (triagedAs, triaged) = await watcher.ToldAsOnceAsync((_, incident) => incident.Verdict == "malicious", ct);
        Assert.Equal("IncidentTriaged", triagedAs);
        Assert.Equal((opened.IncidentId, "open", 0.97), (triaged.Id, triaged.State, triaged.Confidence));
    }

    [Fact]
    public async Task A_browser_is_told_when_an_incident_is_auto_resolved_escalated_and_closed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchAsync("tenant-live-states", ct);
        var benign = IncidentListApi.Opened("tenant-live-states", "alice@contoso.example", Nine);
        var suspicious = IncidentListApi.Opened("tenant-live-states", "bob@contoso.example", Nine);

        await api.TellAsync(benign, ct, benign, benign.Triaged("benign", 0.9, Nine.AddMinutes(1)), benign.AutoResolved(Nine.AddMinutes(1)));
        await api.TellAsync(
            suspicious, ct, suspicious, suspicious.Triaged("suspicious", 0.6, Nine.AddMinutes(1)), suspicious.Escalated(Nine.AddMinutes(1)));

        await watcher.ToldAsOnceAsync((message, incident) => incident.Id == benign.IncidentId && message == "IncidentAutoResolved", ct);
        await watcher.ToldAsOnceAsync((message, incident) => incident.Id == suspicious.IncidentId && message == "IncidentEscalated", ct);

        var escalation = Assert.Single(await api.OpenEscalationsAsync("tenant-live-states", ct));
        await api.ClaimAsync("tenant-live-states", escalation.Id, "alice", ct);
        await api.CloseAsync("tenant-live-states", escalation.Id, "alice", "false-positive", ct);

        var (closedAs, closed) = await watcher.ToldAsOnceAsync((_, incident) => incident.State == "closed", ct);
        Assert.Equal("EscalationClosed", closedAs);
        Assert.Equal((suspicious.IncidentId, "false-positive"), (closed.Id, closed.Outcome));
    }

    [Fact]
    public async Task A_browser_is_told_when_an_alert_joins_an_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchAsync("tenant-live-joined", ct);
        var opened = IncidentListApi.Opened("tenant-live-joined", "bob@contoso.example", Nine);

        await api.TellAsync(opened, ct, opened, opened.Joined("Sign-in from Lagos", "medium", Nine));

        await watcher.ToldAsOnceAsync((message, incident) => incident.Id == opened.IncidentId && message == "AlertJoinedIncident", ct);
    }

    [Fact]
    public async Task A_browser_is_told_of_its_own_tenants_incidents_only()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchAsync("tenant-live-mine", ct);
        var theirs = IncidentListApi.Opened("tenant-live-theirs", "bob@contoso.example", Nine);
        var mine = IncidentListApi.Opened("tenant-live-mine", "bob@contoso.example", Nine);

        await api.TellAsync(theirs, ct, theirs);
        await api.IncidentOnceAsync("tenant-live-theirs", theirs.IncidentId, _ => true, ct);
        await api.TellAsync(mine, ct, mine);

        await watcher.ToldOnceAsync(incident => incident.Id == mine.IncidentId, ct);
        Assert.DoesNotContain(watcher.Told, incident => incident.Id == theirs.IncidentId);
    }

    [Fact]
    public async Task A_browser_that_watches_another_tenant_is_no_longer_told_of_the_first()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchAsync(["tenant-live-before", "tenant-live-after"], "tenant-live-before", ct);
        await watcher.WatchTenantAsync("tenant-live-after", ct);
        var before = IncidentListApi.Opened("tenant-live-before", "bob@contoso.example", Nine);
        var after = IncidentListApi.Opened("tenant-live-after", "bob@contoso.example", Nine);

        await api.TellAsync(before, ct, before);
        await api.IncidentOnceAsync("tenant-live-before", before.IncidentId, _ => true, ct);
        await api.TellAsync(after, ct, after);

        await watcher.ToldOnceAsync(incident => incident.Id == after.IncidentId, ct);
        Assert.DoesNotContain(watcher.Told, incident => incident.Id == before.IncidentId);
    }

    [Fact]
    public async Task Watching_a_tenant_id_that_is_too_long_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var watcher = await api.WatchAsync("tenant-live-valid", ct);

        await Assert.ThrowsAsync<HubException>(() => watcher.WatchTenantAsync(new string('t', 101), ct));
    }
}
