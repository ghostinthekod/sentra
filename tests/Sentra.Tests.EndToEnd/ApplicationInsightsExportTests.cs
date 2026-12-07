using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.EndToEnd;

/// <summary>Ticket 30, ADR 0027: in Azure a host sends its telemetry to Application Insights, which Container Apps names for it.</summary>
public sealed partial class ApplicationInsightsExportTests
{
    [Fact]
    public async Task A_host_given_an_application_insights_connection_string_sends_its_telemetry_there()
    {
        var ct = TestContext.Current.CancellationToken;
        using var insights = new RecordingCollector();

        var builder = Host.CreateApplicationBuilder(
        [
            $"--APPLICATIONINSIGHTS_CONNECTION_STRING=InstrumentationKey=00000000-0000-0000-0000-000000000001;IngestionEndpoint={insights.Address}/",
        ]);
        builder.AddSentraTelemetry();
        using (var host = builder.Build())
        {
            await host.StartAsync(ct);
            using var source = new ActivitySource("Wolverine");
            using (source.StartActivity("a message handled"))
            {
                LogLineForApplicationInsights(host.Services.GetRequiredService<ILogger<ApplicationInsightsExportTests>>());
            }

            // Stopping and disposing the host flushes the exporters.
            await host.StopAsync(ct);
        }

        Assert.Contains("/v2.1/track", insights.Paths);
    }

    [Fact]
    public async Task Without_one_a_host_sends_nothing_to_application_insights()
    {
        var ct = TestContext.Current.CancellationToken;
        var builder = Host.CreateApplicationBuilder([]);
        builder.AddSentraTelemetry();
        using var host = builder.Build();

        await host.StartAsync(ct);
        await host.StopAsync(ct);

        Assert.DoesNotContain(host.Services.GetServices<IHostedService>(), service => service.GetType().FullName!.Contains("AzureMonitor", StringComparison.Ordinal));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A line for Application Insights")]
    private static partial void LogLineForApplicationInsights(ILogger logger);
}
