using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.EndToEnd;

/// <summary>A host with the shared telemetry setup, pointed at a collector that only records which signals arrive.</summary>
public sealed partial class OtlpExportTests
{
    [Fact]
    public async Task A_host_sends_traces_logs_and_metrics_to_the_collector_named_in_its_environment()
    {
        var ct = TestContext.Current.CancellationToken;
        var port = FreePort();
        using var collector = new HttpListener();
        collector.Prefixes.Add($"http://localhost:{port}/");
        collector.Start();
        var received = new ConcurrentDictionary<string, bool>();
        var collecting = RecordPathsAsync(collector, received);

        using (var host = BuildHost($"http://localhost:{port}"))
        {
            await host.StartAsync(ct);
            using var source = new ActivitySource("Wolverine");
            using (source.StartActivity("a message handled"))
            {
                LogLineForTheCollector(host.Services.GetRequiredService<ILogger<OtlpExportTests>>());
            }

            // Stopping flushes what the exporters still hold.
            await host.StopAsync(ct);
        }

        collector.Stop();
        await collecting;
        Assert.Equal(["/v1/logs", "/v1/metrics", "/v1/traces"], received.Keys.Order());
    }

    [Fact]
    public void A_host_with_no_collector_named_sets_up_no_exporter()
    {
        Assert.Contains(BuilderFor("http://localhost:4318").Services, MentionsOtlp);
        Assert.DoesNotContain(BuilderFor(collector: null).Services, MentionsOtlp);
    }

    private static bool MentionsOtlp(ServiceDescriptor service) =>
        $"{service.ServiceType} {service.ImplementationType} {service.ImplementationInstance?.GetType()}"
            .Contains("Otlp", StringComparison.Ordinal);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A line for the collector")]
    private static partial void LogLineForTheCollector(ILogger logger);

    private static IHost BuildHost(string? collector) => BuilderFor(collector).Build();

    private static HostApplicationBuilder BuilderFor(string? collector)
    {
        string[] args = collector is null
            ? []
            : [$"--OTEL_EXPORTER_OTLP_ENDPOINT={collector}", "--OTEL_EXPORTER_OTLP_PROTOCOL=http/protobuf"];
        var builder = Host.CreateApplicationBuilder(args);
        builder.AddSentraTelemetry();
        return builder;
    }

    private static async Task RecordPathsAsync(HttpListener collector, ConcurrentDictionary<string, bool> received)
    {
        try
        {
            while (collector.IsListening)
            {
                var context = await collector.GetContextAsync();
                received[context.Request.Url!.AbsolutePath] = true;
                context.Response.StatusCode = (int)HttpStatusCode.OK;
                context.Response.Close();
            }
        }
        catch (Exception stopped) when (stopped is HttpListenerException or ObjectDisposedException)
        {
            // The listener was stopped: the test is over.
        }
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
