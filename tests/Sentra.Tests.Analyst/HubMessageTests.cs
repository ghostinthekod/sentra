using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;
using Sentra.Analyst.Host;

namespace Sentra.Tests.Analyst;

/// <summary>The web app listens for each message a hub sends, by name, from a list it shares with these tests.</summary>
public sealed class HubMessageTests
{
    [Fact]
    public void The_web_app_listens_for_every_message_the_incidents_hub_sends()
    {
        var sent = Enum.GetValues<IncidentFact>().Select(IncidentsHub.MessageFor).Order();

        Assert.Equal(sent, WebAppHubMessages.Incidents.Order());
    }

    [Fact]
    public void The_web_app_listens_for_every_message_the_approvals_hub_sends()
    {
        var sent = Enum.GetValues<HeldActionStatus>().Select(ApprovalsHub.MessageFor).Distinct().Order();

        Assert.Equal(sent, WebAppHubMessages.Approvals.Order());
    }
}
