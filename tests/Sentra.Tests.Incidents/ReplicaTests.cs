using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sentra.Contracts;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;
using TenantId = Sentra.Contracts.TenantId;
using IncidentTriaged = Sentra.Contracts.IncidentTriaged;

namespace Sentra.Tests.Incidents;

/// <summary>Two Pipeline Workers on one database and broker, as two replicas of the host would run (ADR 0001).</summary>
[Collection(PipelineWorkerTests.Name)]
public sealed class ReplicaTests(PipelineWorkerFixture worker)
{
    private const int Entities = 12;
    private const int AlertsPerEntity = 6;
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Two_workers_apply_the_alerts_about_each_entity_in_the_order_they_were_announced()
    {
        var ct = TestContext.Current.CancellationToken;
        using var second = await worker.StartReplicaAsync(PipelineWorkerFixture.SettleDelay, ct);
        await worker.WaitForWorkersSharingTheAlertsTopicAsync(2, ct);

        var alerts = AlertsInAnnouncedOrder("tenant-two-workers");
        foreach (var alert in alerts)
        {
            await worker.PublishAsync(alert, ct);
        }

        await AssertOneIncidentPerEntityWithItsAlertsInOrderAsync("tenant-two-workers", alerts, ct);
        await second.StopAsync(ct);
        await worker.WaitForWorkersSharingTheAlertsTopicAsync(1, ct);
    }

    [Fact]
    public async Task Stopping_one_worker_mid_stream_loses_no_alert_and_duplicates_none()
    {
        var ct = TestContext.Current.CancellationToken;
        using var second = await worker.StartReplicaAsync(PipelineWorkerFixture.SettleDelay, ct);
        await worker.WaitForWorkersSharingTheAlertsTopicAsync(2, ct);

        var alerts = AlertsInAnnouncedOrder("tenant-worker-stops");
        var half = alerts.Count / 2;
        foreach (var alert in alerts.Take(half))
        {
            await worker.PublishAsync(alert, ct);
        }

        var stopping = second.StopAsync(ct);
        foreach (var alert in alerts.Skip(half))
        {
            await worker.PublishAsync(alert, ct);
        }

        await stopping;
        await AssertOneIncidentPerEntityWithItsAlertsInOrderAsync("tenant-worker-stops", alerts, ct);
        await worker.WaitForWorkersSharingTheAlertsTopicAsync(1, ct);
    }

    [Fact]
    public async Task A_triage_scheduled_before_the_worker_stops_runs_after_a_new_worker_starts()
    {
        var ct = TestContext.Current.CancellationToken;
        var longSettleDelay = TimeSpan.FromSeconds(20);
        await worker.StopWorkerAsync(ct);
        try
        {
            var alert = AlertAbout("tenant-restart", entity: 0, sequence: 0);
            using (var first = await worker.StartReplicaAsync(longSettleDelay, ct))
            {
                await worker.PublishAsync(alert, ct);
                await worker.IncidentsOnceAlertIsHandledAsync("tenant-restart", alert.AlertId, ct);
                await first.StopAsync(ct);
            }

            var untriaged = Assert.Single(await worker.IncidentsAsync("tenant-restart", ct));
            Assert.Null(untriaged.Verdict);
        }
        finally
        {
            await worker.StartWorkerAsync(ct);
        }

        var triaged = Assert.Single(await worker.IncidentsOnceTriagedAsync("tenant-restart", expectedIncidents: 1, ct));
        Assert.Equal("Suspicious", triaged.Verdict);
    }

    [Fact]
    public async Task A_triage_overtaken_by_a_new_alert_is_handled_again_and_gives_way_to_the_triage_of_both_alerts()
    {
        var ct = TestContext.Current.CancellationToken;
        var engine = new GatedTriageEngine("tenant-overtaken");
        var deadLettersBefore = await worker.CountDeadLettersAsync(ct);
        await worker.StopWorkerAsync(ct);
        try
        {
            using var gated = await worker.StartReplicaAsync(
                PipelineWorkerFixture.SettleDelay, services => services.AddSingleton<ITriageEngine>(engine), ct);
            var first = AlertAbout("tenant-overtaken", entity: 0, sequence: 0);
            var second = AlertAbout("tenant-overtaken", entity: 0, sequence: 1) with { Severity = "high" };

            await worker.PublishAsync(first, ct);
            await engine.FirstTriageStarted.WaitAsync(TimeSpan.FromSeconds(60), ct);
            await worker.PublishAsync(second, ct);
            await worker.IncidentsOnceAlertIsHandledAsync("tenant-overtaken", second.AlertId, ct);
            engine.LetFirstTriageFinish();

            var incident = Assert.Single(await worker.IncidentsOnceTriagedAsync("tenant-overtaken", expectedIncidents: 1, ct));
            Assert.Equal("Malicious", incident.Verdict);
            var verdicts = worker.MessagesAbout<IncidentTriaged>(
                Topics.Incidents, "sentra.incident-triaged", "tenant-overtaken", TimeSpan.FromSeconds(10));
            Assert.Equal(["malicious"], verdicts.Select(triaged => triaged.Verdict));
            Assert.Equal(deadLettersBefore, await worker.CountDeadLettersAsync(ct));
            await gated.StopAsync(ct);
        }
        finally
        {
            await worker.StartWorkerAsync(ct);
        }
    }

    // An alert applied before an earlier one about the same entity would be refused by the incident the later
    // one opened and would open a second incident, so one incident per entity, opened by the first alert, shows the order.
    private async Task AssertOneIncidentPerEntityWithItsAlertsInOrderAsync(
        string tenantId, List<AlertReceived> alerts, CancellationToken ct)
    {
        var incidents = await worker.IncidentsOnceAsync(
            tenantId, stored => stored.Sum(incident => incident.AlertIds.Length) == alerts.Count, ct);

        Assert.Equal(Entities, incidents.Count);
        Assert.All(incidents, incident =>
        {
            var ofEntity = alerts.Where(alert => alert.EntityId == incident.EntityId).ToList();
            Assert.Equal(ofEntity[0].ReceivedAt, incident.OpenedAt);
            Assert.Equal(ofEntity.Select(alert => alert.AlertId).Order(), incident.AlertIds.Order());
        });
    }

    // Round-robin over the entities, so the alerts about one entity are spread through the stream.
    private static List<AlertReceived> AlertsInAnnouncedOrder(string tenantId) =>
        [.. from sequence in Enumerable.Range(0, AlertsPerEntity)
            from entity in Enumerable.Range(0, Entities)
            select AlertAbout(tenantId, entity, sequence)];

    private static AlertReceived AlertAbout(string tenantId, int entity, int sequence)
    {
        var receivedAt = Nine.AddSeconds(sequence);
        return new AlertReceived(
            new TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "user", $"user-{entity}@contoso.example",
            "Many failed sign-ins", "medium", receivedAt.AddMinutes(-1), receivedAt);
    }
}

/// <summary>
/// The rules, except that the first triage of one tenant waits until the test lets it finish. A triage left over
/// from another test's tenant passes straight through, so that it cannot be mistaken for the one the test waits on.
/// </summary>
internal sealed class GatedTriageEngine(string tenantId) : ITriageEngine
{
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _mayFinish = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _triages;

    public Task FirstTriageStarted => _started.Task;

    public void LetFirstTriageFinish() => _mayFinish.SetResult();

    public async Task<TriageOutcome> JudgeAsync(Incident incident, CancellationToken ct)
    {
        if (incident.TenantId.Value == tenantId && Interlocked.Increment(ref _triages) == 1)
        {
            _started.SetResult();
            await _mayFinish.Task.WaitAsync(ct);
        }

        return new TriageOutcome(TriageRules.Judge(incident), [], TriageDecider.Rules);
    }
}
