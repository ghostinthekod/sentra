using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sentra.Contracts;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;
using DomainTenantId = Sentra.Incidents.Domain.TenantId;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class PastIncidentLookupWorkerTests(PipelineWorkerFixture worker)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly Entity Server = new(EntityKind.Device, "srv-backup-01");
    private static readonly Verdict Malicious = new(VerdictKind.Malicious, 0.9, ["Ransomware note written"]);

    [Fact]
    public async Task A_low_alert_ends_malicious_when_the_entity_had_a_malicious_incident_before()
    {
        var ct = TestContext.Current.CancellationToken;
        await StoreAsync("tenant-repeat", Server, Nine.AddDays(-2), "Ransomware note written", Malicious, ct);

        var incident = await LowAlertTriagedByAgentAsync("tenant-repeat", incidentsOfTheTenant: 2, ct);

        // Without the earlier incident the same alert is benign: see the next test.
        Assert.Equal(("Open", "Malicious"), (incident.Status, incident.Verdict));
    }

    [Fact]
    public async Task A_low_alert_ends_benign_when_only_another_tenants_entity_of_that_name_had_a_malicious_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        await StoreAsync("tenant-attacked-elsewhere", Server, Nine.AddDays(-2), "Ransomware note written", Malicious, ct);

        var incident = await LowAlertTriagedByAgentAsync("tenant-first-time", incidentsOfTheTenant: 1, ct);

        Assert.Equal(("Resolved", "Benign"), (incident.Status, incident.Verdict));
    }

    [Fact]
    public async Task The_lookup_of_past_incidents_and_what_it_found_are_stored_with_the_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        await StoreAsync("tenant-repeat-trail", Server, Nine.AddDays(-2), "Ransomware note written", Malicious, ct);

        var incident = await LowAlertTriagedByAgentAsync("tenant-repeat-trail", incidentsOfTheTenant: 2, ct);

        var (tool, _, result) = Assert.Single(await worker.TrailOfAsync(incident.Id, ct));
        Assert.Equal("GetPastIncidents", tool);
        Assert.Contains("Ransomware note written", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_history_gives_an_entitys_latest_incidents_before_the_moment_newest_first()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "tenant-incident-history";
        foreach (var day in Enumerable.Range(1, 12))
        {
            await StoreAsync(tenant, Server, Nine.AddDays(-day), $"Alert {day}", day == 1 ? Malicious : null, ct);
        }

        await StoreAsync(tenant, Server, Nine, "Opened at the moment itself", null, ct);
        await StoreAsync(tenant, new Entity(EntityKind.Device, "another-server"), Nine.AddDays(-1), "Another entity", null, ct);
        await StoreAsync("tenant-incident-history-other", Server, Nine.AddDays(-1), "Another tenant", null, ct);
        await using var scope = worker.CreateWorkerScope();

        var found = await scope.ServiceProvider.GetRequiredService<IIncidentHistory>()
            .EarlierAsync(new DomainTenantId(tenant), Server, Nine, ct);

        Assert.Equal(Enumerable.Range(1, 10).Select(day => $"Alert {day}"), found.Select(past => Assert.Single(past.AlertTitles)));
        Assert.Equal((Nine.AddDays(-1), IncidentStatus.Open, VerdictKind.Malicious), (found[0].OpenedAt, found[0].Status, found[0].Verdict));
        Assert.Null(found[1].Verdict);
    }

    [Fact]
    public async Task The_history_gives_a_past_incidents_alert_titles_in_the_order_the_alerts_occurred()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenant = new DomainTenantId("tenant-incident-history-order");
        var opened = Nine.AddDays(-1);
        var incident = Incident.Open(
            IncidentId.New(), tenant, Server, Alert("Arrived first, occurred last", occurredAt: opened, receivedAt: opened), PipelineWorkerFixture.Window);
        Assert.True(incident.TryAdd(Alert("Arrived last, occurred first", occurredAt: opened.AddMinutes(-5), receivedAt: opened.AddMinutes(1))));
        await using var scope = worker.CreateWorkerScope();
        scope.ServiceProvider.GetRequiredService<IIncidentRepository>().Add(incident);
        await scope.ServiceProvider.GetRequiredService<IIncidentsUnitOfWork>().CommitAsync([], ct);

        var found = await scope.ServiceProvider.GetRequiredService<IIncidentHistory>().EarlierAsync(tenant, Server, Nine, ct);

        Assert.Equal(["Arrived last, occurred first", "Arrived first, occurred last"], Assert.Single(found).AlertTitles);
    }

    private static IncidentAlert Alert(string title, DateTimeOffset occurredAt, DateTimeOffset receivedAt) =>
        new(new AlertId(Guid.CreateVersion7()), title, Severity.High, occurredAt, receivedAt);

    private async Task StoreAsync(string tenantId, Entity entity, DateTimeOffset openedAt, string alertTitle, Verdict? verdict, CancellationToken ct)
    {
        var alert = new IncidentAlert(new AlertId(Guid.CreateVersion7()), alertTitle, Severity.High, openedAt, openedAt);
        var incident = Incident.Open(IncidentId.New(), new DomainTenantId(tenantId), entity, alert, PipelineWorkerFixture.Window);
        if (verdict is not null)
        {
            Assert.True(incident.TryRecordVerdict(verdict, [], TriageDecider.Agent, alertCount: 1, openedAt));
        }

        await using var scope = worker.CreateWorkerScope();
        scope.ServiceProvider.GetRequiredService<IIncidentRepository>().Add(incident);
        await scope.ServiceProvider.GetRequiredService<IIncidentsUnitOfWork>().CommitAsync([], ct);
    }

    /// <summary>The incident a low alert about the server opens, from a worker whose agent looks up past incidents.</summary>
    private async Task<StoredIncident> LowAlertTriagedByAgentAsync(string tenantId, int incidentsOfTheTenant, CancellationToken ct)
    {
        await worker.StopWorkerAsync(ct);
        try
        {
            using var withAgent = await worker.StartWorkerWithAgentAsync(ScriptedModels.LooksUpPastIncidents(), ct);
            await worker.PublishAsync(
                new AlertReceived(
                    new Sentra.Contracts.TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "device", Server.Id,
                    "Unusual volume of file reads", "low", Nine.AddMinutes(-1), Nine),
                ct);
            var incidents = await worker.IncidentsOnceTriagedAsync(tenantId, incidentsOfTheTenant, ct);
            await withAgent.StopAsync(ct);
            return incidents[^1];
        }
        finally
        {
            await worker.StartWorkerAsync(ct);
        }
    }
}
