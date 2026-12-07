using System.Net;
using Sentra.Contracts;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Response;

/// <summary>Ticket 33, ADR 0026: the Response Worker lists and replays its own dead letters, for an operator only.</summary>
[Collection(ResponseWorkerTests.Name)]
public sealed class DeadLetterTests(ResponseWorkerFixture worker)
{
    [Fact]
    public async Task A_request_set_aside_is_listed_for_an_operator_with_what_it_was_and_why_it_failed()
    {
        var ct = TestContext.Current.CancellationToken;
        var failing = Request("tenant-worker-dead-letter");
        worker.Staged.Break(failing.IncidentId);
        await worker.PublishAsync(failing, ct);
        using var operatorClient = worker.OperatorClient(TestTokens.ForOperator());

        var listed = await OperatorEndpoints.DeadLetterAboutAsync(operatorClient, failing.IncidentId.ToString(), ct);

        Assert.Equal("sentra.request-response-action", listed.MessageType);
        Assert.Equal(typeof(InvalidOperationException).FullName, listed.ExceptionType);
        Assert.Equal($"Staged failure for incident {failing.IncidentId}", listed.Reason);
    }

    [Fact]
    public async Task Replaying_a_request_once_the_cause_is_fixed_handles_it_and_takes_it_off_the_list()
    {
        var ct = TestContext.Current.CancellationToken;
        var failing = Request("tenant-worker-replay");
        worker.Staged.Break(failing.IncidentId);
        await worker.PublishAsync(failing, ct);
        using var operatorClient = worker.OperatorClient(TestTokens.ForOperator());
        var deadLetter = await OperatorEndpoints.DeadLetterAboutAsync(operatorClient, failing.IncidentId.ToString(), ct);
        worker.Staged.Fix(failing.IncidentId);

        using var response = await OperatorEndpoints.ReplayAsync(operatorClient, deadLetter.Id, ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(failing.IncidentId, Assert.Single(await worker.ActionsOnceAsync("tenant-worker-replay", expected: 1, ct)).IncidentId);
        Assert.DoesNotContain(await OperatorEndpoints.DeadLettersAsync(operatorClient, ct), letter => letter.Id == deadLetter.Id);
    }

    [Fact]
    public async Task A_dead_letter_that_does_not_exist_cannot_be_replayed()
    {
        using var operatorClient = worker.OperatorClient(TestTokens.ForOperator());

        using var response = await OperatorEndpoints.ReplayAsync(operatorClient, Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task Only_an_operator_sees_the_dead_letters(bool signedInAsAnAnalyst, HttpStatusCode refused)
    {
        using var client = worker.OperatorClient(signedInAsAnAnalyst ? TestTokens.ForTenants("tenant-worker-dead-letter") : null);

        using var listed = await client.GetAsync(new Uri("/dead-letters", UriKind.Relative), TestContext.Current.CancellationToken);
        using var replayed = await OperatorEndpoints.ReplayAsync(client, Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        Assert.Equal(refused, listed.StatusCode);
        Assert.Equal(refused, replayed.StatusCode);
    }

    private static RequestResponseAction Request(string tenantId) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), "device", "laptop-17", 0.9, ["Most severe alert is critical"],
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
}
