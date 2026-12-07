using System.Text.Json;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Simulator;

/// <summary>
/// The web app sends the same scenarios as the simulator, from a JSON file of its own.
/// This fails when the two differ, so that one is not changed without the other.
/// </summary>
public sealed class WebAppScenariosTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void The_web_app_offers_the_scenarios_of_the_catalogue()
    {
        var offered = JsonSerializer.Deserialize<WebScenario[]>(File.ReadAllText(ScenariosFile()), Web)!;

        Assert.Equal(ScenarioCatalogue.All.Select(Flat), offered.Select(Flat));
    }

    private static string Flat(Scenario scenario) =>
        Flat(scenario.Name, scenario.Description, scenario.Alerts.Select(alert =>
            new WebAlert(alert.SourceAlertId, alert.EntityKind, alert.EntityId, alert.Title, alert.Severity, (int)alert.Age.TotalMinutes)));

    private static string Flat(WebScenario scenario) => Flat(scenario.Name, scenario.Description, scenario.Alerts);

    private static string Flat(string name, string description, IEnumerable<WebAlert> alerts) =>
        $"{name} | {description} | {string.Join("; ", alerts)}";

    private static string ScenariosFile() =>
        Path.Combine(RepositoryRoot.Path, "src", "Sentra.Web", "src", "scenarios", "scenarios.json");

    private sealed record WebScenario(string Name, string Description, WebAlert[] Alerts);

    private sealed record WebAlert(
        string SourceAlertId, string EntityKind, string EntityId, string Title, string Severity, int AgeMinutes);
}
