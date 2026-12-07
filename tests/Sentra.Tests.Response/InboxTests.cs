using Sentra.Contracts;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Response;

/// <summary>
/// The worker marks the message it handles as handled in the transaction that stores what it changed (ADR 0021), so a
/// crash cannot leave the change stored and the message still waiting to be handled.
/// </summary>
[Collection(ResponseWorkerTests.Name)]
public sealed class InboxTests(ResponseWorkerFixture worker)
{
    [Fact]
    public async Task A_request_is_marked_handled_in_the_transaction_that_stores_its_response_action()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = new RequestResponseAction(
            new TenantId("tenant-inbox"), Guid.CreateVersion7(), "device", "laptop-17", 0.97, ["Ransomware note found."], ResponseWorkerFixture.Now);

        await worker.PublishAsync(request, ct);
        await worker.ActionsOnceAsync("tenant-inbox", expected: 1, ct);

        var inbox = Assert.Single(worker.InboxAtCommit.RowsOf(message => message is RequestResponseAction handled && handled.IncidentId == request.IncidentId));
        var stored = await worker.InboxAtCommit.TransactionOfAsync("response.response_actions", "incident_id", request.IncidentId, ct);
        Assert.Equal(new InboxRow("Handled", stored), inbox);
    }
}
