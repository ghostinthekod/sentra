using Sentra.Contracts;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class EscalationTests(PipelineWorkerFixture worker)
{
    private const string Escalated = "sentra.incident-escalated";
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ReadTopicFor = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_suspicious_verdict_announces_that_the_incident_was_escalated()
    {
        var ct = TestContext.Current.CancellationToken;

        // The rules call a medium alert suspicious.
        await worker.PublishAsync(Alert("tenant-escalated", "medium"), ct);

        var incident = Assert.Single(await worker.IncidentsOnceTriagedAsync("tenant-escalated", expectedIncidents: 1, ct));
        var escalated = Assert.Single(worker.MessagesAbout<IncidentEscalated>(Topics.Incidents, Escalated, "tenant-escalated", ReadTopicFor));
        Assert.Equal(
            (new TenantId("tenant-escalated"), incident.Id, "device", "srv-backup-01", 0.6, PipelineWorkerFixture.Now),
            (escalated.TenantId, escalated.IncidentId, escalated.EntityKind, escalated.EntityId, escalated.Confidence, escalated.EscalatedAt));
        Assert.Contains("Most severe alert is medium", Assert.Single(escalated.Reasons), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_benign_verdict_announces_no_escalation()
    {
        var ct = TestContext.Current.CancellationToken;

        await worker.PublishAsync(Alert("tenant-not-escalated", "low"), ct);

        await worker.IncidentsOnceTriagedAsync("tenant-not-escalated", expectedIncidents: 1, ct);
        Assert.Empty(worker.RecordsContaining(Topics.Incidents, Escalated, "tenant-not-escalated", ReadTopicFor));
    }

    private static AlertReceived Alert(string tenantId, string severity) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "device", "srv-backup-01",
            "Unusual volume of file reads", severity, Nine.AddMinutes(-1), Nine);
}
