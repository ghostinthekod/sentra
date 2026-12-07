using Sentra.Contracts;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class ResponseRequestTests(PipelineWorkerFixture worker)
{
    private const string RequestIdentity = "sentra.request-response-action";
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ReadTopicFor = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_malicious_verdict_requests_a_response_action_on_the_responses_topic()
    {
        var ct = TestContext.Current.CancellationToken;

        // The rules call a critical alert malicious.
        await worker.PublishAsync(Alert("tenant-response-requested", "critical"), ct);

        var incident = Assert.Single(await worker.IncidentsOnceTriagedAsync("tenant-response-requested", expectedIncidents: 1, ct));
        var record = Assert.Single(worker.RecordsContaining(Topics.Responses, RequestIdentity, "tenant-response-requested", ReadTopicFor));
        Assert.Equal("tenant-response-requested:device:srv-backup-01", record.Message.Key);
        var request = Assert.Single(
            worker.MessagesAbout<RequestResponseAction>(Topics.Responses, RequestIdentity, "tenant-response-requested", ReadTopicFor));
        Assert.Equal(
            (new TenantId("tenant-response-requested"), incident.Id, "device", "srv-backup-01", 0.9, PipelineWorkerFixture.Now),
            (request.TenantId, request.IncidentId, request.EntityKind, request.EntityId, request.Confidence, request.RequestedAt));
        Assert.Contains("Most severe alert is critical", Assert.Single(request.Reasons), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_suspicious_verdict_requests_no_response_action()
    {
        var ct = TestContext.Current.CancellationToken;

        await worker.PublishAsync(Alert("tenant-no-response", "medium"), ct);

        await worker.IncidentsOnceTriagedAsync("tenant-no-response", expectedIncidents: 1, ct);
        Assert.Empty(worker.RecordsContaining(Topics.Responses, RequestIdentity, "tenant-no-response", ReadTopicFor));
    }

    private static AlertReceived Alert(string tenantId, string severity) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "device", "srv-backup-01",
            "Files encrypted in bulk", severity, Nine.AddMinutes(-1), Nine);
}
