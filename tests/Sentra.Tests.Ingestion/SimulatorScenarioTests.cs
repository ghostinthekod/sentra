using Sentra.Simulator;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Ingestion;

/// <summary>The simulator is an alert source like any other, so it is tested against the real Ingestion API.</summary>
public sealed class SimulatorScenarioTests(IngestionApi api) : IClassFixture<IngestionApi>
{
    private static readonly DateTimeOffset SimulatorNow = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Sending_a_scenario_stores_each_alert_and_sending_it_again_adds_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var scenario = ScenarioCatalogue.Find("phishing")!;
        var sender = new ScenarioSender(api.Client, new FixedClock(SimulatorNow));

        var first = await sender.SendAsync("tenant-simulated", scenario, ct);
        var second = await sender.SendAsync("tenant-simulated", scenario, ct);

        Assert.Equal(scenario.Alerts.Select(alert => alert.SourceAlertId), first.Select(sent => sent.SourceAlertId));
        Assert.All(first, sent => Assert.Equal("accepted", sent.Outcome));
        Assert.All(second, sent => Assert.Equal("alreadyReceived", sent.Outcome));
        Assert.Equal(scenario.Alerts.Count, await api.CountStoredAlertsAsync("tenant-simulated", ct));
    }

    [Fact]
    public async Task Each_alert_occurred_its_age_before_the_moment_of_sending()
    {
        var ct = TestContext.Current.CancellationToken;
        var scenario = ScenarioCatalogue.Find("impossible-travel")!;

        await new ScenarioSender(api.Client, new FixedClock(SimulatorNow)).SendAsync("tenant-aged", scenario, ct);

        var occurredAt = await api.OccurredAtOfStoredAlertsAsync("tenant-aged", ct);
        Assert.Equal(
            scenario.Alerts.ToDictionary(alert => alert.SourceAlertId, alert => SimulatorNow - alert.Age),
            occurredAt);
    }

    [Fact]
    public async Task An_alert_the_api_refuses_is_reported_with_the_status_code()
    {
        var ct = TestContext.Current.CancellationToken;
        var scenario = ScenarioCatalogue.Find("phishing")!;
        var tooLongTenantId = new string('t', 101);

        var sent = await new ScenarioSender(api.Client, new FixedClock(SimulatorNow)).SendAsync(tooLongTenantId, scenario, ct);

        Assert.All(sent, alert => Assert.Equal("refused (400)", alert.Outcome));
    }

    [Fact]
    public async Task A_run_with_a_token_prints_the_scenario_and_one_line_per_alert_and_succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var handler = api.CreateHandler();

        var exitCode = await Run(handler, output, error)
            .RunAsync(["--tenant", "tenant-run", "--scenario", "false-positive", "--url", "http://localhost", "--token", TestTokens.ForTenants("tenant-run")], ct);

        Assert.Equal(0, exitCode);
        Assert.Empty(error.ToString());
        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("false-positive: ", lines[0], StringComparison.Ordinal);
        Assert.Equal(
            ["  false-positive-1: accepted", "  false-positive-2: accepted", "  false-positive-3: accepted"],
            lines[1..]);
    }

    [Fact]
    public async Task A_run_with_a_bad_command_line_prints_the_error_and_fails()
    {
        var ct = TestContext.Current.CancellationToken;
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var handler = api.CreateHandler();

        var exitCode = await Run(handler, output, error).RunAsync(["--tenant", "tenant-run"], ct);

        Assert.Equal(1, exitCode);
        Assert.Empty(output.ToString());
        Assert.Contains("--scenario is missing", error.ToString(), StringComparison.Ordinal);
        Assert.Contains(SimulatorCommand.Usage, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_against_an_unreachable_api_says_so_and_fails()
    {
        var ct = TestContext.Current.CancellationToken;
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var handler = new UnreachableApi();

        var exitCode = await Run(handler, output, error)
            .RunAsync(["--tenant", "tenant-run", "--scenario", "phishing", "--url", "http://localhost:1"], ct);

        Assert.Equal(1, exitCode);
        Assert.Contains("http://localhost:1", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_that_is_cancelled_says_so_and_fails()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var handler = api.CreateHandler();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var exitCode = await Run(handler, output, error)
            .RunAsync(["--tenant", "tenant-run", "--scenario", "phishing", "--url", "http://localhost"], cancelled.Token);

        Assert.Equal(1, exitCode);
        Assert.Contains("cancelled", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static SimulatorRun Run(HttpMessageHandler handler, TextWriter output, TextWriter error) =>
        new(handler, new FixedClock(SimulatorNow), output, error);

    private sealed class UnreachableApi : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No connection could be made.");
    }
}
