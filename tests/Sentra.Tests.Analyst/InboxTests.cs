using Sentra.Contracts;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Analyst;

/// <summary>
/// The API marks the message it handles as handled in the transaction that stores what it changed (ADR 0021), so a
/// crash cannot leave the change stored and the message still waiting to be handled.
/// </summary>
[Collection(AnalystApiTests.Name)]
public sealed class InboxTests(AnalystApi api)
{
    [Fact]
    public async Task An_escalated_incident_is_marked_handled_in_the_transaction_that_opens_its_escalation()
    {
        var ct = TestContext.Current.CancellationToken;

        var listed = await api.AnOpenEscalationAsync("tenant-inbox", "bob@contoso.example", ct);

        var inbox = Assert.Single(api.InboxAtCommit.RowsOf(message => message is IncidentEscalated handled && handled.IncidentId == listed.IncidentId));
        var stored = await api.InboxAtCommit.TransactionOfAsync("analyst.escalations", "incident_id", listed.IncidentId, ct);
        Assert.Equal(new InboxRow("Handled", stored), inbox);
    }
}
