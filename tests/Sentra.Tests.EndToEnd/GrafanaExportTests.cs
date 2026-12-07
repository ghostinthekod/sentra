using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.EndToEnd;

/// <summary>ADR 0008, ticket 27: next to the Aspire dashboard, a host also sends its telemetry to the local Grafana stack.</summary>
public sealed partial class GrafanaExportTests
{
    [Fact]
    public async Task A_host_sends_traces_metrics_and_logs_to_the_dashboard_and_to_grafana_and_sentras_own_meters_are_among_them()
    {
        var ct = TestContext.Current.CancellationToken;
        using var dashboard = new RecordingCollector();
        using var grafana = new RecordingCollector();

        string[] args =
        [
            $"--OTEL_EXPORTER_OTLP_ENDPOINT={dashboard.Address}",
            "--OTEL_EXPORTER_OTLP_PROTOCOL=http/protobuf",
            $"--Telemetry:GrafanaOtlpEndpoint={grafana.Address}",
        ];
        var builder = Host.CreateApplicationBuilder(args);
        builder.AddSentraTelemetry();
        using (var host = builder.Build())
        {
            await host.StartAsync(ct);
            using var source = new ActivitySource("Wolverine");
            using (source.StartActivity("a message handled"))
            {
                LogLineForGrafana(host.Services.GetRequiredService<ILogger<GrafanaExportTests>>());

                // The meter factory owns the meter and keeps it until the host is disposed, which flushes the exporters.
                host.Services.GetRequiredService<IMeterFactory>().Create("Sentra.Incidents")
                    .CreateHistogram<double>("sentra.triage.duration").Record(1.5);
            }

            await host.StopAsync(ct);
        }

        Assert.Superset(new HashSet<string> { "/v1/logs", "/v1/metrics", "/v1/traces" }, dashboard.Paths);
        Assert.Superset(new HashSet<string> { "/v1/logs", "/v1/metrics", "/v1/traces" }, grafana.Paths);
        Assert.Contains("sentra.triage.duration", grafana.Bodies, StringComparison.Ordinal);
    }

    // Grafana's panels take a rate over one minute, which needs at least two samples in that minute: the host must send its
    // metrics more often than the exporter's default of once a minute, while it runs and not only when it stops.
    [Fact]
    public async Task A_running_host_sends_its_metrics_to_grafana_within_seconds()
    {
        var ct = TestContext.Current.CancellationToken;
        using var grafana = new RecordingCollector();
        var builder = Host.CreateApplicationBuilder([$"--Telemetry:GrafanaOtlpEndpoint={grafana.Address}"]);
        builder.AddSentraTelemetry();
        using var host = builder.Build();
        await host.StartAsync(ct);

        const string metric = "sentra.triage.duration";
        var limit = TimeSpan.FromSeconds(15);
        host.Services.GetRequiredService<IMeterFactory>().Create("Sentra.Incidents").CreateHistogram<double>(metric).Record(1.5);
        var sent = await ReceivedWithinAsync(grafana, metric, limit, ct);

        await host.StopAsync(ct);
        Assert.True(sent, $"The running host sent no metrics to Grafana within {limit.TotalSeconds} seconds.");
    }

    // ADR 0008: the triage agent's calls to the model are spans of a source of Sentra's own; any source named Sentra.* is sent.
    [Fact]
    public async Task A_host_sends_the_spans_of_sentras_own_sources()
    {
        var ct = TestContext.Current.CancellationToken;
        using var grafana = new RecordingCollector();
        var builder = Host.CreateApplicationBuilder([$"--Telemetry:GrafanaOtlpEndpoint={grafana.Address}"]);
        builder.AddSentraTelemetry();
        using (var host = builder.Build())
        {
            await host.StartAsync(ct);
            using var source = new ActivitySource("Sentra.AnySource");
            source.StartActivity("chat claude-haiku")?.Dispose();
            await host.StopAsync(ct);
        }

        Assert.Contains("chat claude-haiku", grafana.Bodies, StringComparison.Ordinal);
    }

    // Real time, not a TimeProvider: the OpenTelemetry reader exports on a timer of its own.
    private static async Task<bool> ReceivedWithinAsync(RecordingCollector collector, string text, TimeSpan limit, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        bool Received() => collector.Bodies.Contains(text, StringComparison.Ordinal);
        while (watch.Elapsed < limit && !Received())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        return Received();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A line for Grafana")]
    private static partial void LogLineForGrafana(ILogger logger);
}
