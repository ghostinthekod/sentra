namespace Sentra.Tests.Simulator;

public sealed class SimulatorCommandTests
{
    [Fact]
    public void Tenant_scenario_and_url_are_read_from_the_command_line()
    {
        var parsed = SimulatorCommand.Parse(["--tenant", "tenant-a", "--scenario", "phishing", "--url", "http://localhost:5080"]);

        Assert.Null(parsed.Error);
        Assert.NotNull(parsed.Command);
        Assert.Equal("tenant-a", parsed.Command.TenantId);
        Assert.Equal("phishing", parsed.Command.Scenario.Name);
        Assert.Equal(new Uri("http://localhost:5080"), parsed.Command.IngestionUrl);
        Assert.Null(parsed.Command.AccessToken);
    }

    [Fact]
    public void An_access_token_is_read_from_the_command_line_when_given()
    {
        var parsed = SimulatorCommand.Parse(
            ["--tenant", "tenant-a", "--scenario", "phishing", "--url", "http://localhost:5080", "--token", "a.b.c"]);

        Assert.Equal("a.b.c", parsed.Command?.AccessToken);
    }

    [Theory]
    [InlineData("--scenario phishing --url http://localhost:5080", "--tenant")]
    [InlineData("--tenant tenant-a --url http://localhost:5080", "--scenario")]
    [InlineData("--tenant tenant-a --scenario phishing", "--url")]
    [InlineData("--tenant tenant-a --scenario phishing --url not-a-url", "--url")]
    [InlineData("--tenant tenant-a --scenario phishing --url ftp://localhost", "--url")]
    public void A_missing_or_unusable_option_is_reported_by_name(string commandLine, string expectedInError)
    {
        var parsed = SimulatorCommand.Parse(commandLine.Split(' '));

        Assert.Null(parsed.Command);
        Assert.Contains(expectedInError, parsed.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_scenario_is_reported_with_the_scenarios_that_exist()
    {
        var parsed = SimulatorCommand.Parse(["--tenant", "tenant-a", "--scenario", "meteor-strike", "--url", "http://localhost:5080"]);

        Assert.Null(parsed.Command);
        Assert.Contains("meteor-strike", parsed.Error, StringComparison.Ordinal);
        Assert.Contains("impossible-travel", parsed.Error, StringComparison.Ordinal);
    }
}
