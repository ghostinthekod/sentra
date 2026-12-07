using Aspire.Hosting.ApplicationModel;

namespace Sentra.AppHost;

/// <summary>The local Grafana stack of ADR 0008: one grafana/otel-lgtm container, set up from files under <c>observability/</c>.</summary>
internal static class SentraGrafana
{
    // Pinned, because the files below are written against this image's layout and collector.
    private const string Image = "grafana/otel-lgtm";
    private const string Tag = "0.42.0";

    private const string Observability = "../../observability";
    private const string Provisioning = "/otel-lgtm/grafana/conf/provisioning";

    public static IResourceBuilder<ContainerResource> AddSentraGrafana(
        this IDistributedApplicationBuilder builder, IResourceBuilder<KafkaServerResource> kafka) =>
        builder.AddContainer("grafana", Image, Tag)
            .WithHttpEndpoint(targetPort: 3000, name: "http")
            .WithHttpHealthCheck("/api/health", endpointName: "http")
            .WithHttpEndpoint(targetPort: 4318, name: "otlp")
            .WithBindMount($"{Observability}/grafana/dashboards", "/otel-lgtm/sentra/dashboards", isReadOnly: true)
            .WithBindMount($"{Observability}/grafana/provisioning/dashboards/sentra.yaml", $"{Provisioning}/dashboards/sentra.yaml", isReadOnly: true)
            .WithBindMount($"{Observability}/grafana/provisioning/alerting/sentra.yaml", $"{Provisioning}/alerting/sentra.yaml", isReadOnly: true)

            // The collector reads Kafka's consumer group lag beside what the hosts send it.
            .WithBindMount($"{Observability}/otelcol-kafka.yaml", "/otel-lgtm/sentra/otelcol-kafka.yaml", isReadOnly: true)
            .WithArgs("--otelcol-config=file:/otel-lgtm/sentra/otelcol-kafka.yaml")
            .WithEnvironment("SENTRA_KAFKA_BROKERS", kafka.Resource.InternalEndpoint.Property(EndpointProperty.HostAndPort))
            .WaitFor(kafka);

    /// <summary>Sends the host's telemetry to Grafana too, beside the Aspire dashboard.</summary>
    public static IResourceBuilder<THost> WithGrafana<THost>(
        this IResourceBuilder<THost> host, IResourceBuilder<ContainerResource> grafana)
        where THost : IResourceWithEnvironment =>
        host.WithEnvironment("Telemetry__GrafanaOtlpEndpoint", grafana.GetEndpoint("otlp"));
}
