using YamlDotNet.RepresentationModel;
using static Sentra.Tests.Deployment.RenderedChart;

namespace Sentra.Tests.Deployment;

/// <summary>
/// Ticket 31, ADR 0028: what Sentra's chart asks of a Kubernetes cluster. Rendered, not deployed: a deployment to the local
/// cluster is the script's job, and these tests need no cluster.
/// </summary>
public sealed class HelmChartTests
{
    private static readonly string[] Hosts = ["ingestion", "pipeline", "response", "projections", "analyst"];

    // As a cluster with KEDA installed reports its API.
    private const string WithKeda = "--api-versions=keda.sh/v1alpha1";

    [Fact]
    public async Task Every_host_is_probed_for_life_on_one_path_and_for_readiness_on_another()
    {
        var chart = await RenderAsync();

        foreach (var host in Hosts)
        {
            var container = FirstContainer(chart.Named("Deployment", $"sentra-{host}"));
            Assert.Equal("/health/live", Text(container, "livenessProbe", "httpGet", "path"));
            Assert.Equal("/health/ready", Text(container, "readinessProbe", "httpGet", "path"));
        }
    }

    [Fact]
    public async Task Connection_strings_come_from_a_secret_and_every_other_setting_from_a_config_map()
    {
        var chart = await RenderAsync();

        var settings = (YamlMappingNode)At(chart.Named("ConfigMap", "sentra-settings"), "data")!;
        Assert.DoesNotContain(settings.Children.Keys, key => key.ToString().StartsWith("ConnectionStrings", StringComparison.Ordinal));
        var connections = (YamlMappingNode)At(chart.Named("Secret", "sentra-connections"), "stringData")!;
        Assert.Contains(new YamlScalarNode("ConnectionStrings__sentra"), connections.Children.Keys);
        Assert.Contains(new YamlScalarNode("ConnectionStrings__kafka"), connections.Children.Keys);

        foreach (var host in Hosts)
        {
            var sources = Items(FirstContainer(chart.Named("Deployment", $"sentra-{host}")), "envFrom").ToList();
            Assert.Contains(sources, source => Text(source, "configMapRef", "name") == "sentra-settings");
            Assert.Contains(sources, source => Text(source, "secretRef", "name") == "sentra-connections");
        }
    }

    [Fact]
    public async Task No_model_is_called_from_the_cluster_the_rules_triage()
    {
        var chart = await RenderAsync();

        Assert.Equal("Rules", Text(chart.Named("ConfigMap", "sentra-settings"), "data", "Incidents__Triage__Engine"));
    }

    [Theory]
    [InlineData("pipeline", "sentra-pipeline", "sentra.alerts")]
    [InlineData("response", "sentra-response", "sentra.responses")]
    public async Task With_keda_a_worker_scales_on_its_consumer_groups_lag_up_to_the_partition_count(
        string worker, string consumerGroup, string topic)
    {
        var chart = await RenderAsync(WithKeda);

        var scaling = chart.Named("ScaledObject", $"sentra-{worker}");
        Assert.Equal($"sentra-{worker}", Text(scaling, "spec", "scaleTargetRef", "name"));
        Assert.Equal("1", Text(scaling, "spec", "minReplicaCount"));

        // More replicas than partitions would sit idle; order per entity holds because a partition has one reader.
        Assert.Equal("12", Text(scaling, "spec", "maxReplicaCount"));
        var trigger = Items(scaling, "spec", "triggers").Single();
        Assert.Equal("kafka", Text(trigger, "type"));
        Assert.Equal(consumerGroup, Text(trigger, "metadata", "consumerGroup"));
        Assert.Equal(topic, Text(trigger, "metadata", "topic"));
    }

    [Fact]
    public async Task Without_keda_in_the_cluster_no_scaling_object_is_rendered()
    {
        var chart = await RenderAsync();

        Assert.Empty(chart.OfKind("ScaledObject"));
    }

    [Fact]
    public async Task The_two_apis_and_only_they_are_reached_through_the_ingress()
    {
        var chart = await RenderAsync();

        var backends = chart.OfKind("Ingress")
            .SelectMany(ingress => Items(ingress, "spec", "rules"))
            .SelectMany(rule => Items(rule, "http", "paths"))
            .Select(path => Text(path, "backend", "service", "name"))
            .Order();

        Assert.Equal(["sentra-analyst", "sentra-ingestion"], backends);
    }

    [Fact]
    public async Task With_managed_postgres_and_kafka_the_chart_runs_neither_and_uses_the_given_connection_strings()
    {
        var chart = await RenderAsync(
            "--set", "postgres.enabled=false", "--set", "kafka.enabled=false",
            "--set", "connections.sentra=Host=managed;Database=sentra", "--set", "connections.kafka=managed:9093");

        Assert.Empty(chart.OfKind("StatefulSet"));
        var connections = chart.Named("Secret", "sentra-connections");
        Assert.Equal("Host=managed;Database=sentra", Text(connections, "stringData", "ConnectionStrings__sentra"));
        Assert.Equal("managed:9093", Text(connections, "stringData", "ConnectionStrings__kafka"));
    }

    [Fact]
    public async Task Every_host_gets_a_minute_to_migrate_before_its_liveness_counts()
    {
        var chart = await RenderAsync();

        foreach (var host in Hosts)
        {
            var container = FirstContainer(chart.Named("Deployment", $"sentra-{host}"));
            Assert.Equal("/health/live", Text(container, "startupProbe", "httpGet", "path"));
            Assert.Equal("2", Text(container, "startupProbe", "periodSeconds"));
            Assert.Equal("30", Text(container, "startupProbe", "failureThreshold"));
        }
    }

    [Fact]
    public async Task With_keda_the_scaled_workers_leave_their_replica_count_to_it_and_the_others_keep_one()
    {
        var chart = await RenderAsync(WithKeda);

        Assert.Null(Text(chart.Named("Deployment", "sentra-pipeline"), "spec", "replicas"));
        Assert.Null(Text(chart.Named("Deployment", "sentra-response"), "spec", "replicas"));
        foreach (var host in (string[])["ingestion", "analyst", "projections"])
        {
            Assert.Equal("1", Text(chart.Named("Deployment", $"sentra-{host}"), "spec", "replicas"));
        }
    }

    [Theory]
    [InlineData("connections.kafka=managed:9093")]
    [InlineData("connections.sentra=Host=elsewhere;Database=sentra")]
    public async Task A_changed_connection_rolls_the_hosts_which_read_it_only_at_start(string changed)
    {
        const string Managed = "connections.sentra=Host=managed;Database=sentra";
        string[] before = ["--set", "postgres.enabled=false", "--set", "kafka.enabled=false", "--set", Managed, "--set", "connections.kafka=managed:9092"];

        var first = await RenderAsync(before);
        var second = await RenderAsync([.. before, "--set", changed]);

        foreach (var host in Hosts)
        {
            Assert.NotEqual(PodAnnotations(first, host), PodAnnotations(second, host));
        }
    }

    [Fact]
    public async Task The_apis_are_named_under_the_ingress_domain()
    {
        var chart = await RenderAsync();

        var names = Items(chart.Named("Ingress", "sentra"), "spec", "rules").Select(rule => Text(rule, "host")).Order();

        Assert.Equal(["analyst.sentra.localhost", "ingestion.sentra.localhost"], names);
    }

    [Theory]
    [InlineData("postgres.enabled=false", "connections.sentra")]
    [InlineData("kafka.enabled=false", "connections.kafka")]
    public async Task Switching_off_a_local_service_without_naming_the_managed_one_is_refused(string switchedOff, string missing)
    {
        var refusal = await RenderFailureAsync("--set", switchedOff);

        Assert.Contains(missing, refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_database_password_is_made_at_install_and_kept_in_no_file()
    {
        var values = await File.ReadAllTextAsync(Path.Combine(ChartFolder, "values.yaml"), TestContext.Current.CancellationToken);
        var chart = await RenderAsync();

        Assert.DoesNotContain("password", values, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(Text(chart.Named("Secret", "sentra-postgres"), "stringData", "password")));
    }

    private static string PodAnnotations(RenderedChart chart, string host) =>
        At(chart.Named("Deployment", $"sentra-{host}"), "spec", "template", "metadata", "annotations")?.ToString() ?? string.Empty;
}
