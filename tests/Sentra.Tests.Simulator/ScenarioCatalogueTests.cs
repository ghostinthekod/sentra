namespace Sentra.Tests.Simulator;

public sealed class ScenarioCatalogueTests
{
    private static readonly string[] EntityKinds = ["user", "device"];

    [Fact]
    public void The_catalogue_offers_the_three_documented_scenarios()
    {
        Assert.Equal(["false-positive", "impossible-travel", "phishing"], ScenarioCatalogue.All.Select(scenario => scenario.Name).Order());
    }

    [Fact]
    public void Every_scenario_is_a_described_set_of_alerts_about_one_user_or_device()
    {
        Assert.All(ScenarioCatalogue.All, scenario =>
        {
            Assert.NotEmpty(scenario.Description);
            Assert.NotEmpty(scenario.Alerts);
            Assert.Single(scenario.Alerts.Select(alert => (alert.EntityKind, alert.EntityId)).Distinct());
            Assert.Contains(scenario.Alerts[0].EntityKind, EntityKinds);
        });
    }

    [Fact]
    public void A_scenario_is_found_by_name_and_an_unknown_name_is_not()
    {
        Assert.Equal("phishing", ScenarioCatalogue.Find("phishing")?.Name);
        Assert.Null(ScenarioCatalogue.Find("meteor-strike"));
    }
}
