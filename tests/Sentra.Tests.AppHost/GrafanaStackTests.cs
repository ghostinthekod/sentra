using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace Sentra.Tests.AppHost;

/// <summary>
/// Ticket 27: the local Grafana stack the AppHost starts, its dashboard and its lag alert. Needs a running container
/// runtime. Reaches no model: the rules decide.
/// </summary>
public sealed class GrafanaStackTests
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(8);

    // What the pipeline dashboard draws; each must reach Prometheus for its panel to show anything.
    private static readonly string[] DashboardMetrics =
    [
        "kafka_consumer_group_lag_sum_ratio",
        "sentra_triage_duration_seconds_bucket",
        "wolverine_messages_sent_Messages_total",
        "wolverine_messages_succeeded_Messages_total",
    ];

    [Fact]
    public async Task The_hosts_metrics_and_the_kafka_lag_reach_grafana_and_the_pipeline_dashboard_is_loaded()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var app = await StartedAsync(timeout.Token);
        using var grafana = app.CreateHttpClient("grafana", "http");

        await PostAlertAsync(app, $"tenant-graphed-{Guid.NewGuid():N}", $"user-{Guid.NewGuid():N}@contoso.example", timeout.Token);

        var names = await MetricNamesOnceAsync(grafana, DashboardMetrics, timeout.Token);
        Assert.Superset(new HashSet<string>(DashboardMetrics), names);
        using var dashboard = await grafana.GetAsync(new Uri("/api/dashboards/uid/sentra-pipeline", UriKind.Relative), timeout.Token);
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
    }

    [Fact]
    public async Task Stopping_the_pipeline_worker_while_alerts_keep_arriving_fires_the_lag_alert()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var app = await StartedAsync(timeout.Token);
        using var grafana = app.CreateHttpClient("grafana", "http");

        // Kafka reports a group's lag only on partitions it has committed an offset on, so every alert here is about one
        // entity: one key, one partition. Once the worker has read the first, its lag is known; then the worker is stopped.
        var tenant = $"tenant-behind-{Guid.NewGuid():N}";
        await PostAlertAsync(app, tenant, Entity, timeout.Token);
        await PipelineLagKnownAsync(grafana, timeout.Token);
        await app.ResourceCommands.ExecuteCommandAsync("pipeline", KnownResourceCommands.StopCommand, timeout.Token);

        var firing = await LagAlertFiringWhileAlertsArriveAsync(app, grafana, tenant, timeout.Token);

        Assert.True(firing, "The lag alert did not fire while the Pipeline Worker was stopped.");
    }

    private static async Task<bool> LagAlertFiringWhileAlertsArriveAsync(
        DistributedApplication app, HttpClient grafana, string tenant, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(4);
        while (DateTime.UtcNow < deadline)
        {
            for (var i = 0; i < 10; i++)
            {
                await PostAlertAsync(app, tenant, Entity, ct);
            }

            if (await LagAlertIsFiringAsync(grafana, ct))
            {
                return true;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }

        return false;
    }

    private static async Task PipelineLagKnownAsync(HttpClient grafana, CancellationToken ct)
    {
        var query = Uri.EscapeDataString("kafka_consumer_group_lag_sum_ratio{group=\"sentra-pipeline\"}");
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        while (DateTime.UtcNow < deadline)
        {
            using var body = await grafana.GetFromJsonAsync<JsonDocument>($"/api/datasources/proxy/uid/prometheus/api/v1/query?query={query}", ct);
            if (body!.RootElement.GetProperty("data").GetProperty("result").GetArrayLength() > 0)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }

        throw new TimeoutException("Kafka reported no lag for the Pipeline Worker's group after three minutes.");
    }

    private static async Task<bool> LagAlertIsFiringAsync(HttpClient grafana, CancellationToken ct)
    {
        using var alerts = await grafana.GetFromJsonAsync<JsonDocument>("/api/alertmanager/grafana/api/v2/alerts?active=true", ct);
        return alerts!.RootElement.EnumerateArray().Any(alert =>
            alert.GetProperty("labels").TryGetProperty("alertname", out var name)
            && name.GetString() == "Sentra consumer lag"
            && alert.GetProperty("labels").GetProperty("group").GetString() == "sentra-pipeline");
    }

    // Polls, because the hosts export every few seconds and the collector reads Kafka every five.
    private static async Task<HashSet<string>> MetricNamesOnceAsync(HttpClient grafana, IEnumerable<string> expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        HashSet<string> names = [];
        while (DateTime.UtcNow < deadline)
        {
            using var response = await grafana.GetAsync(
                new Uri("/api/datasources/proxy/uid/prometheus/api/v1/label/__name__/values", UriKind.Relative), ct);
            if (response.IsSuccessStatusCode)
            {
                using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                names = [.. body.RootElement.GetProperty("data").EnumerateArray().Select(name => name.GetString()!)];
                if (names.IsSupersetOf(expected))
                {
                    return names;
                }
            }

            // Kept for the failure message: which names did arrive.
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }

        return names;
    }

    private const string Entity = "behind@contoso.example";

    private static async Task PostAlertAsync(DistributedApplication app, string tenant, string entityId, CancellationToken ct)
    {
        using var ingestion = app.CreateHttpClient("ingestion");
        var alert = new
        {
            sourceAlertId = Guid.NewGuid().ToString(),
            entity = new { kind = "user", id = entityId },
            title = "Sign-in from a new country",
            severity = "medium",
            occurredAt = DateTimeOffset.UtcNow,
        };
        using var posted = await ingestion.PostAsJsonAsync($"/tenants/{tenant}/alerts", alert, ct);
        Assert.Equal(HttpStatusCode.Accepted, posted.StatusCode);
    }

    private static async Task<DistributedApplication> StartedAsync(CancellationToken ct)
    {
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Sentra_AppHost>(ct);
        var pipeline = builder.Resources.OfType<IResourceWithEnvironment>().Single(resource => resource.Name == "pipeline");
        builder.CreateResourceBuilder(pipeline)
            .WithEnvironment("Incidents__Triage__Engine", "Rules")
            .WithEnvironment("Incidents__Triage__Model__Provider", "Ollama")
            .WithEnvironment("Incidents__Triage__Claude__ApiKey", string.Empty);
        var app = await builder.BuildAsync(ct);
        await app.StartAsync(ct);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("ingestion", ct);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("grafana", ct);
        await app.ResourceNotifications.WaitForResourceAsync("pipeline", KnownResourceStates.Running, ct);
        return app;
    }
}
