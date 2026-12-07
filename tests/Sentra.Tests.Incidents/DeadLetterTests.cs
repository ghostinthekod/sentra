using System.Net;
using Sentra.Contracts;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Incidents;

/// <summary>Ticket 33, ADR 0026: the Pipeline Worker lists and replays its own dead letters, for an operator only.</summary>
[Collection(PipelineWorkerTests.Name)]
public sealed class DeadLetterTests(PipelineWorkerFixture worker)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_alert_that_breaks_the_contract_is_listed_for_an_operator_with_what_it_was_and_why_it_failed()
    {
        var ct = TestContext.Current.CancellationToken;
        var kind = $"printer-{Guid.NewGuid():N}";
        await worker.PublishAsync(AlertAbout("tenant-pipeline-dead-letter", kind), ct);
        using var operatorClient = worker.OperatorClient(TestTokens.ForOperator());

        var listed = await OperatorEndpoints.DeadLetterAboutAsync(operatorClient, kind, ct);

        Assert.Equal("sentra.alert-received", listed.MessageType);
        Assert.Equal(typeof(ArgumentOutOfRangeException).FullName, listed.ExceptionType);
    }

    [Fact]
    public async Task A_dead_letter_is_handed_back_to_be_handled_again_on_an_operators_request()
    {
        var ct = TestContext.Current.CancellationToken;
        var kind = $"printer-{Guid.NewGuid():N}";
        await worker.PublishAsync(AlertAbout("tenant-pipeline-replay", kind), ct);
        using var operatorClient = worker.OperatorClient(TestTokens.ForOperator());
        var deadLetter = await OperatorEndpoints.DeadLetterAboutAsync(operatorClient, kind, ct);
        var setAsideBy = await worker.DeadLetterWrittenByAsync(deadLetter.Id, ct);

        using var response = await OperatorEndpoints.ReplayAsync(operatorClient, deadLetter.Id, ct);

        // The contract is still broken, so the alert is handled again, fails, and is set aside by a new write. A replay that
        // did nothing would leave the first write in place. That a replay fixed in the meantime is handled and leaves the
        // list is shown by the Response Worker's and the Analyst API's tests, on the same code.
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await worker.DeadLetterRewrittenAsync(deadLetter.Id, setAsideBy, ct);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task Only_an_operator_sees_the_dead_letters(bool signedInAsAnAnalyst, HttpStatusCode refused)
    {
        using var client = worker.OperatorClient(signedInAsAnAnalyst ? TestTokens.ForTenants("tenant-pipeline-dead-letter") : null);

        using var listed = await client.GetAsync(new Uri("/dead-letters", UriKind.Relative), TestContext.Current.CancellationToken);
        using var replayed = await OperatorEndpoints.ReplayAsync(client, Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        Assert.Equal(refused, listed.StatusCode);
        Assert.Equal(refused, replayed.StatusCode);
    }

    private static AlertReceived AlertAbout(string tenantId, string entityKind) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", entityKind, "printer-3",
            "Paper jam with a payload", "high", Nine.AddMinutes(-1), Nine);
}
