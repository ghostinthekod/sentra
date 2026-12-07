using System.Net;
using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class DeadLetterTests(AnalystApi api)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_message_that_keeps_failing_is_set_aside_after_its_retries_and_the_next_one_is_handled()
    {
        var ct = TestContext.Current.CancellationToken;
        var poison = Escalated("tenant-poison", Nine);
        api.Faults.Break(poison.IncidentId);
        await PublishAsync(poison, ct);

        // Same key, so it waits behind the poison message.
        await PublishAsync(Escalated("tenant-poison", Nine.AddMinutes(10)), ct);

        Assert.Single(await api.OpenEscalationsOnceAsync("tenant-poison", expected: 1, ct));
        await api.DeadLetterAboutAsync(poison.IncidentId.ToString(), ct);
        Assert.Equal(4, api.Faults.TimesFailed(poison.IncidentId));
    }

    [Fact]
    public async Task A_dead_letter_is_listed_with_what_it_was_and_why_it_failed()
    {
        var ct = TestContext.Current.CancellationToken;
        var poison = Escalated("tenant-dead-letter", Nine);
        api.Faults.Break(poison.IncidentId);
        var before = DateTimeOffset.UtcNow;
        await PublishAsync(poison, ct);

        var listed = await api.DeadLetterAboutAsync(poison.IncidentId.ToString(), ct);

        Assert.Equal("sentra.incident-escalated", listed.MessageType);
        Assert.Equal(typeof(InvalidOperationException).FullName, listed.ExceptionType);
        Assert.Equal($"Staged failure for incident {poison.IncidentId}", listed.Reason);
        Assert.InRange(listed.SentAt, before.AddSeconds(-1), DateTimeOffset.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task Replaying_a_dead_letter_once_the_cause_is_fixed_handles_it_and_takes_it_off_the_list()
    {
        var ct = TestContext.Current.CancellationToken;
        var poison = Escalated("tenant-replay", Nine);
        api.Faults.Break(poison.IncidentId);
        await PublishAsync(poison, ct);
        var deadLetter = await api.DeadLetterAboutAsync(poison.IncidentId.ToString(), ct);
        api.Faults.Fix(poison.IncidentId);

        using var response = await api.ReplayAsync(deadLetter.Id, ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.DoesNotContain(await api.DeadLettersAsync(ct), letter => letter.Id == deadLetter.Id);
        var listed = Assert.Single(await api.OpenEscalationsOnceAsync("tenant-replay", expected: 1, ct));
        Assert.Equal(poison.IncidentId, listed.IncidentId);
    }

    [Fact]
    public async Task Replaying_a_message_that_was_handled_in_the_meantime_changes_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var poison = Escalated("tenant-replay-handled", Nine);
        api.Faults.Break(poison.IncidentId);
        await PublishAsync(poison, ct);
        var deadLetter = await api.DeadLetterAboutAsync(poison.IncidentId.ToString(), ct);
        api.Faults.Fix(poison.IncidentId);
        await PublishAsync(poison, ct);
        await api.OpenEscalationsOnceAsync("tenant-replay-handled", expected: 1, ct);

        using var response = await api.ReplayAsync(deadLetter.Id, ct);

        // A later incident about the same entity is handled after the replay: once it is listed, the replay is done.
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await PublishAsync(Escalated("tenant-replay-handled", Nine.AddMinutes(10)), ct);
        var listed = await api.OpenEscalationsOnceAsync("tenant-replay-handled", expected: 2, ct);
        Assert.Single(listed, escalation => escalation.IncidentId == poison.IncidentId);
        Assert.DoesNotContain(await api.DeadLettersAsync(ct), letter => letter.Id == deadLetter.Id);
    }

    [Fact]
    public async Task A_message_that_breaks_the_contract_is_set_aside_at_its_first_failure()
    {
        var ct = TestContext.Current.CancellationToken;
        var broken = Escalated("tenant-broken-contract", Nine);
        api.Faults.BreakForGood(broken.IncidentId);
        await PublishAsync(broken, ct);

        var listed = await api.DeadLetterAboutAsync(broken.IncidentId.ToString(), ct);

        // The kind of failure a real contract break gives: an entity kind the API does not know.
        Assert.Equal(typeof(ArgumentOutOfRangeException).FullName, listed.ExceptionType);
        Assert.Equal(1, api.Faults.TimesFailed(broken.IncidentId));
    }

    [Fact]
    public async Task Dead_letters_are_listed_newest_first()
    {
        var ct = TestContext.Current.CancellationToken;
        var older = Escalated("tenant-dead-letter-order", Nine);
        var newer = Escalated("tenant-dead-letter-order", Nine.AddMinutes(10));
        api.Faults.BreakForGood(older.IncidentId);
        api.Faults.BreakForGood(newer.IncidentId);
        await PublishAsync(older, ct);
        await api.DeadLetterAboutAsync(older.IncidentId.ToString(), ct);
        await PublishAsync(newer, ct);
        await api.DeadLetterAboutAsync(newer.IncidentId.ToString(), ct);

        var listed = (await api.DeadLettersAsync(ct)).Select(letter => letter.Reason).ToList();

        Assert.True(
            listed.IndexOf($"Staged failure for incident {newer.IncidentId}") < listed.IndexOf($"Staged failure for incident {older.IncidentId}"));
    }

    [Fact]
    public async Task Every_dead_letter_is_listed_however_many_there_are()
    {
        var ct = TestContext.Current.CancellationToken;
        var broken = Enumerable.Range(0, 120).Select(number => Escalated("tenant-many-dead-letters", Nine.AddSeconds(number))).ToList();
        foreach (var message in broken)
        {
            api.Faults.BreakForGood(message.IncidentId);
            await PublishAsync(message, ct);
        }

        await api.DeadLetterAboutAsync(broken[^1].IncidentId.ToString(), ct);

        var reasons = (await api.DeadLettersAsync(ct)).Select(letter => letter.Reason).ToHashSet();
        Assert.All(broken, message => Assert.Contains($"Staged failure for incident {message.IncidentId}", reasons));
    }

    [Fact]
    public async Task A_replayed_message_that_fails_again_comes_back_as_a_dead_letter()
    {
        var ct = TestContext.Current.CancellationToken;
        var poison = Escalated("tenant-replay-fails", Nine);
        api.Faults.Break(poison.IncidentId);
        await PublishAsync(poison, ct);
        var deadLetter = await api.DeadLetterAboutAsync(poison.IncidentId.ToString(), ct);

        using var response = await api.ReplayAsync(deadLetter.Id, ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await WaitForAsync(() => api.Faults.TimesFailed(poison.IncidentId) == 8, ct);
        await api.DeadLetterAboutAsync(poison.IncidentId.ToString(), ct);
        Assert.Empty(await api.OpenEscalationsAsync("tenant-replay-fails", ct));
    }

    [Fact]
    public async Task A_dead_letter_that_does_not_exist_cannot_be_replayed()
    {
        using var response = await api.ReplayAsync(Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task WaitForAsync(Func<bool> reached, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (!reached())
        {
            Assert.True(DateTime.UtcNow < deadline, "Not reached after a minute.");
            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
    }

    private Task PublishAsync(IncidentEscalated escalated, CancellationToken ct) =>
        api.PublishAsync(escalated, escalated.TenantId, escalated.EntityKind, escalated.EntityId, ct);

    private static IncidentEscalated Escalated(string tenantId, DateTimeOffset at) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), "user", "bob@contoso.example", 0.6, ["No earlier sign-in from Nigeria"], at);
}
