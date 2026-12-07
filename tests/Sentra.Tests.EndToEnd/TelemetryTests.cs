using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;

namespace Sentra.Tests.EndToEnd;

public sealed class TelemetryTests(TwoHosts hosts) : IClassFixture<TwoHosts>
{
    [Fact]
    public async Task One_alert_is_one_trace_from_the_post_through_kafka_to_the_verdict_and_the_response_request()
    {
        var ct = TestContext.Current.CancellationToken;

        await PostAlertAsync("tenant-traced", ct);
        await hosts.WaitForVerdictAsync("tenant-traced", ct);
        await TwoHosts.WaitForAsync(
            () => TraceOfPostTo("tenant-traced").Find(span => Tag(span, "messaging.message_type") == "sentra.request-response-action"),
            "The span of sending RequestResponseAction", ct);

        var trace = TraceOfPostTo("tenant-traced");
        Assert.Equal(
            [
                (ActivityKind.Server, "POST /tenants/{tenantId}/alerts/", null),
                (ActivityKind.Producer, "send", "sentra.alert-received"),
                (ActivityKind.Consumer, "receive", "sentra.alert-received"),
                (ActivityKind.Internal, "sentra.alert-received", "sentra.alert-received"),
                (ActivityKind.Producer, "send", "sentra.incident-opened"),
                (ActivityKind.Producer, "send", "sentra.alert-joined-incident"),
                (ActivityKind.Internal, "Sentra.Incidents.Application.TriageIncident", "Sentra.Incidents.Application.TriageIncident"),
                (ActivityKind.Producer, "send", "sentra.incident-triaged"),
                (ActivityKind.Producer, "send", "sentra.request-response-action"),
            ],
            trace.Select(span => (span.Kind, span.DisplayName, Tag(span, "messaging.message_type"))));
    }

    [Fact]
    public async Task Log_lines_of_both_hosts_carry_the_trace_id_and_the_tenant_as_structured_values()
    {
        var ct = TestContext.Current.CancellationToken;

        await PostAlertAsync("tenant-logged", ct);
        await hosts.WaitForVerdictAsync("tenant-logged", ct);

        var traceId = TraceOfPostTo("tenant-logged")[0].TraceId;
        var triaged = await TwoHosts.WaitForAsync(
            () => hosts.WorkerLogs.FirstOrDefault(log => IsAbout(log, "Sentra.Incidents.Application.TriageIncidentHandler", traceId, "tenant-logged")),
            "The log line of the triage", ct);
        Assert.EndsWith("of tenant tenant-logged triaged as Malicious", triaged.Message, StringComparison.Ordinal);
        Assert.Contains(hosts.IngestionLogs, log => IsAbout(log, "Sentra.Ingestion.Alerts.ReceiveAlertHandler", traceId, "tenant-logged"));
        Assert.Contains(hosts.WorkerLogs, log => IsAbout(log, "Sentra.Incidents.Application.AlertReceivedHandler", traceId, "tenant-logged"));
    }

    private static bool IsAbout(ExportedLog log, string category, ActivityTraceId traceId, string tenantId) =>
        log.Category == category
        && log.TraceId == traceId
        && log.Attributes.TryGetValue("TenantId", out var tenant) && tenant == tenantId;

    private List<Activity> TraceOfPostTo(string tenantId)
    {
        var post = Assert.Single(
            SpansOnce(), span => span.Kind == ActivityKind.Server && Tag(span, "url.path") == $"/tenants/{tenantId}/alerts");
        return [.. SpansOnce().Where(span => span.TraceId == post.TraceId).OrderBy(span => span.StartTimeUtc)];
    }

    private List<Activity> SpansOnce() => [.. hosts.Spans.DistinctBy(span => span.SpanId)];

    private static string? Tag(Activity span, string key) => span.GetTagItem(key)?.ToString();

    private async Task PostAlertAsync(string tenantId, CancellationToken ct)
    {
        var alert = new
        {
            sourceAlertId = Guid.NewGuid().ToString(),
            entity = new { kind = "user", id = "alice@contoso.example" },
            title = "Credentials entered on a known phishing page",
            severity = "high",
            occurredAt = DateTimeOffset.UtcNow.AddMinutes(-1),
        };
        using var response = await hosts.IngestionApi.PostAsJsonAsync($"/tenants/{tenantId}/alerts", alert, ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }
}
