using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Sentra.ServiceDefaults;

/// <summary>The telemetry every Sentra host exports, set up in one place (ADR 0008).</summary>
public static class Telemetry
{
    // The source Wolverine writes its spans to: sending, receiving and handling a message.
    private const string WolverineSource = "Wolverine";

    // Wolverine names its meter after the service, as "Wolverine:" and the service name: messages handled, failed, and how long they took.
    private const string WolverineMeters = "Wolverine*";

    // Sentra's own meters and sources, such as the triage duration and the triage agent's calls to the model.
    private const string SentraSources = "Sentra.*";

    // The second collector: the local Grafana stack (ticket 27). The AppHost names it; elsewhere it is absent.
    private const string GrafanaEndpointKey = "Telemetry:GrafanaOtlpEndpoint";
    // The setting Application Insights is named by in Azure; the exporter reads it itself.
    private const string ApplicationInsightsKey = "APPLICATIONINSIGHTS_CONNECTION_STRING";

    // One options name per signal: exporters that share a name share one endpoint.
    private const string Grafana = "grafana";

    // Grafana's panels take rates over one minute, which need two samples or more in it; the exporter's default is one a minute.
    private const int GrafanaMetricIntervalMilliseconds = 5_000;

    public static TBuilder AddSentraTelemetry<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging => logging.IncludeFormattedMessage = true);
        var collectors = Collectors.From(builder.Configuration);

        var telemetry = builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => ExportTraces(tracing.AddSource(WolverineSource, SentraSources).AddAspNetCoreInstrumentation(), collectors))
            .WithMetrics(metrics => ExportMetrics(metrics.AddRuntimeInstrumentation().AddMeter(WolverineMeters, SentraSources), collectors))
            .WithLogging(logging => ExportLogs(logging, collectors));

        // ADR 0027: in Azure, the deployment names Application Insights; the same three signals go there too.
        if (collectors.ApplicationInsights)
        {
            telemetry.UseAzureMonitor();
        }

        return builder;
    }

    private static void ExportTraces(TracerProviderBuilder tracing, Collectors collectors)
    {
        if (collectors.Dashboard)
        {
            tracing.AddOtlpExporter();
        }

        if (collectors.Grafana is { } grafana)
        {
            tracing.AddOtlpExporter($"{Grafana}-traces", otlp => ToGrafana(otlp, grafana, "traces"));
        }
    }

    private static void ExportMetrics(MeterProviderBuilder metrics, Collectors collectors)
    {
        if (collectors.Dashboard)
        {
            metrics.AddOtlpExporter();
        }

        if (collectors.Grafana is { } grafana)
        {
            metrics.AddOtlpExporter($"{Grafana}-metrics", (otlp, reader) =>
            {
                ToGrafana(otlp, grafana, "metrics");
                reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = GrafanaMetricIntervalMilliseconds;
            });
        }
    }

    private static void ExportLogs(LoggerProviderBuilder logging, Collectors collectors)
    {
        if (collectors.Dashboard)
        {
            logging.AddOtlpExporter();
        }

        if (collectors.Grafana is { } grafana)
        {
            logging.AddOtlpExporter($"{Grafana}-logs", otlp => ToGrafana(otlp, grafana, "logs"));
        }
    }

    // With an endpoint set in code, the exporter posts to it as given, so the path of the signal is part of it.
    private static void ToGrafana(OtlpExporterOptions otlp, Uri collector, string signal)
    {
        otlp.Endpoint = new Uri(collector, $"/v1/{signal}");
        otlp.Protocol = OtlpExportProtocol.HttpProtobuf;
    }

    /// <summary>
    /// Where telemetry goes: the collector Aspire or Container Apps names, the Grafana stack if the AppHost names one, and
    /// Application Insights if the deployment names it.
    /// </summary>
    private sealed record Collectors(bool Dashboard, Uri? Grafana, bool ApplicationInsights)
    {
        public static Collectors From(IConfiguration configuration) =>
            new(
                !string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]),
                configuration[GrafanaEndpointKey] is { Length: > 0 } address ? new Uri(address) : null,
                !string.IsNullOrWhiteSpace(configuration[ApplicationInsightsKey]));
    }
}
