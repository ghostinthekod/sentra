using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Contracts;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;
using Sentra.Simulator;
using TenantId = Sentra.Contracts.TenantId;
using IncidentTriaged = Sentra.Contracts.IncidentTriaged;
using IncidentAutoResolved = Sentra.Contracts.IncidentAutoResolved;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class TriageTests(PipelineWorkerFixture worker)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ReadTopicFor = TimeSpan.FromSeconds(10);
    private const string Triaged = "sentra.incident-triaged";
    private const string AutoResolved = "sentra.incident-auto-resolved";

    [Theory]
    [InlineData("phishing", "malicious", "Open")]
    [InlineData("impossible-travel", "suspicious", "Open")]
    [InlineData("false-positive", "benign", "Resolved")]
    public async Task Each_simulator_scenario_ends_in_one_verdict_the_rules_intend(string scenarioName, string verdict, string status)
    {
        var ct = TestContext.Current.CancellationToken;
        var tenantId = $"tenant-{scenarioName}";
        var scenario = ScenarioCatalogue.Find(scenarioName)!;

        foreach (var alert in scenario.Alerts.Select((alert, index) => AlertOf(tenantId, alert, Nine.AddSeconds(index))))
        {
            await worker.PublishAsync(alert, ct);
        }

        var incident = Assert.Single(await worker.IncidentsOnceTriagedAsync(tenantId, expectedIncidents: 1, ct));
        Assert.Equal(scenario.Alerts.Count, incident.AlertIds.Length);
        Assert.Equal((status, verdict), (incident.Status, incident.Verdict?.ToLowerInvariant()));

        var triaged = Assert.Single(worker.MessagesAbout<IncidentTriaged>(Topics.Incidents, Triaged, tenantId, ReadTopicFor));
        Assert.Equal(
            (new TenantId(tenantId), incident.Id, incident.EntityId, verdict, PipelineWorkerFixture.Now),
            (triaged.TenantId, triaged.IncidentId, triaged.EntityId, triaged.Verdict, triaged.TriagedAt));
        Assert.InRange(triaged.Confidence, 0.5, 1.0);
        Assert.NotEmpty(triaged.Reasons);
        Assert.Equal(("rules", 0), (triaged.DecidedBy, triaged.Trail?.Count));

        var joined = worker.MessagesAbout<Sentra.Contracts.AlertJoinedIncident>(Topics.Incidents, "sentra.alert-joined-incident", tenantId, ReadTopicFor);
        Assert.Equal(
            scenario.Alerts.Select(alert => (incident.Id, alert.Title, alert.Severity, alert.EntityId)),
            joined.Select(alert => (alert.IncidentId, alert.Title, alert.Severity, alert.EntityId)));
        Assert.Equal(incident.AlertIds.Order(), joined.Select(alert => alert.AlertId).Order());
    }

    [Fact]
    public async Task A_benign_verdict_announces_that_the_incident_was_resolved_under_the_entitys_key()
    {
        var ct = TestContext.Current.CancellationToken;
        var alert = LowAlert("tenant-resolved", Nine);

        await worker.PublishAsync(alert, ct);

        var incident = Assert.Single(await worker.IncidentsOnceTriagedAsync("tenant-resolved", expectedIncidents: 1, ct));
        var record = Assert.Single(worker.RecordsContaining(Topics.Incidents, AutoResolved, "tenant-resolved", ReadTopicFor));
        Assert.Equal("tenant-resolved:device:srv-backup-01", record.Message.Key);
        var resolved = Assert.Single(worker.MessagesAbout<IncidentAutoResolved>(Topics.Incidents, AutoResolved, "tenant-resolved", ReadTopicFor));
        Assert.Equal(
            new IncidentAutoResolved(new TenantId("tenant-resolved"), incident.Id, "device", "srv-backup-01", PipelineWorkerFixture.Now),
            resolved);
    }

    [Fact]
    public async Task A_verdict_that_is_not_benign_announces_no_resolution()
    {
        var ct = TestContext.Current.CancellationToken;

        await worker.PublishAsync(LowAlert("tenant-not-resolved", Nine) with { Severity = "medium" }, ct);

        await worker.IncidentsOnceTriagedAsync("tenant-not-resolved", expectedIncidents: 1, ct);
        Assert.Empty(worker.RecordsContaining(Topics.Incidents, AutoResolved, "tenant-not-resolved", ReadTopicFor));
    }

    [Fact]
    public async Task An_alert_after_a_benign_verdict_opens_a_new_incident_even_inside_the_window()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.PublishAsync(LowAlert("tenant-after-benign", Nine), ct);
        await worker.IncidentsOnceTriagedAsync("tenant-after-benign", expectedIncidents: 1, ct);

        await worker.PublishAsync(LowAlert("tenant-after-benign", Nine.AddMinutes(5)), ct);

        var incidents = await worker.IncidentsOnceTriagedAsync("tenant-after-benign", expectedIncidents: 2, ct);
        Assert.All(incidents, incident => Assert.Single(incident.AlertIds));
    }

    [Fact]
    public async Task A_more_severe_alert_after_a_verdict_joins_the_incident_and_changes_the_verdict()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.PublishAsync(LowAlert("tenant-retriaged", Nine) with { Severity = "medium" }, ct);
        await worker.IncidentsOnceTriagedAsync("tenant-retriaged", expectedIncidents: 1, ct);

        await worker.PublishAsync(LowAlert("tenant-retriaged", Nine.AddMinutes(5)) with { Severity = "high" }, ct);

        var incident = Assert.Single(await worker.IncidentsOnceAsync(
            "tenant-retriaged", incidents => incidents.Any(incident => incident.Verdict == "Malicious"), ct));
        Assert.Equal(2, incident.AlertIds.Length);
        var verdicts = worker.MessagesAbout<IncidentTriaged>(Topics.Incidents, Triaged, "tenant-retriaged", ReadTopicFor);
        Assert.Equal(["suspicious", "malicious"], verdicts.Select(triaged => triaged.Verdict));
    }

    [Fact]
    public async Task Two_changes_to_one_incident_made_at_the_same_moment_do_not_both_commit()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = LowAlert("tenant-concurrent", Nine) with { Severity = "medium" };
        await worker.PublishAsync(first, ct);
        var stored = Assert.Single(await worker.IncidentsOnceTriagedAsync("tenant-concurrent", expectedIncidents: 1, ct));
        await using var one = worker.CreateWorkerScope();
        await using var other = worker.CreateWorkerScope();
        var incidentInOne = await LoadAsync(one, stored.Id, ct);
        var incidentInOther = await LoadAsync(other, stored.Id, ct);

        incidentInOne.TryAdd(DomainAlert(Nine.AddMinutes(1)));
        incidentInOther.TryAdd(DomainAlert(Nine.AddMinutes(2)));
        await one.ServiceProvider.GetRequiredService<IIncidentsUnitOfWork>().CommitAsync([], ct);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => other.ServiceProvider.GetRequiredService<IIncidentsUnitOfWork>().CommitAsync([], ct));
    }

    private static async Task<Incident> LoadAsync(AsyncServiceScope scope, Guid incidentId, CancellationToken ct)
    {
        var tenant = new Sentra.Incidents.Domain.TenantId("tenant-concurrent");
        scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        return (await scope.ServiceProvider.GetRequiredService<IIncidentRepository>().FindAsync(tenant, new IncidentId(incidentId), ct))!;
    }

    private static IncidentAlert DomainAlert(DateTimeOffset receivedAt) =>
        new(new AlertId(Guid.CreateVersion7()), "Unusual volume of file reads", Severity.Low, receivedAt, receivedAt);

    private static AlertReceived LowAlert(string tenantId, DateTimeOffset receivedAt) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "device", "srv-backup-01",
            "Unusual volume of file reads", "low", receivedAt.AddMinutes(-1), receivedAt);

    private static AlertReceived AlertOf(string tenantId, ScenarioAlert alert, DateTimeOffset receivedAt) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), alert.SourceAlertId, alert.EntityKind, alert.EntityId,
            alert.Title, alert.Severity, receivedAt - alert.Age, receivedAt);
}
