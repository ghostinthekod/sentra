using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class EscalationCloseTests(AnalystApi api)
{
    private const string Alice = "alice@sentra.example";
    private const string Carol = "carol@sentra.example";

    [Fact]
    public async Task Closing_takes_the_escalation_off_the_list_and_publishes_the_outcome()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-close", "bob@contoso.example", ct);
        using var claim = await api.ClaimAsync("tenant-close", escalation.Id, Alice, ct);
        var before = DateTimeOffset.UtcNow;

        using var response = await api.CloseAsync("tenant-close", escalation.Id, Alice, "true-positive", ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await api.OpenEscalationsAsync("tenant-close", ct));
        var closed = Assert.Single(await api.ClosedMessagesAsync(escalation.Id, ct));
        Assert.Equal(
            ("tenant-close", escalation.IncidentId, "user", "bob@contoso.example", "true-positive", Alice),
            (closed.TenantId.Value, closed.IncidentId, closed.EntityKind, closed.EntityId, closed.Outcome, closed.ClosedBy));
        Assert.InRange(closed.ClosedAt, before.AddSeconds(-1), DateTimeOffset.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task A_false_positive_is_published_as_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-false-positive", "bob@contoso.example", ct);
        using var claim = await api.ClaimAsync("tenant-false-positive", escalation.Id, Alice, ct);

        using var response = await api.CloseAsync("tenant-false-positive", escalation.Id, Alice, "false-positive", ct);

        Assert.Equal("false-positive", Assert.Single(await api.ClosedMessagesAsync(escalation.Id, ct)).Outcome);
    }

    [Fact]
    public async Task A_closed_escalation_about_a_device_is_published_as_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-close-device", "device", "laptop-17", ct);
        using var claim = await api.ClaimAsync("tenant-close-device", escalation.Id, Alice, ct);

        using var response = await api.CloseAsync("tenant-close-device", escalation.Id, Alice, "true-positive", ct);

        var closed = Assert.Single(await api.ClosedMessagesAsync(escalation.Id, ct));
        Assert.Equal(("device", "laptop-17"), (closed.EntityKind, closed.EntityId));
    }

    [Fact]
    public async Task Of_two_closes_at_the_same_moment_one_wins_and_only_its_outcome_is_published()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-close-race", "bob@contoso.example", ct);
        using var claim = await api.ClaimAsync("tenant-close-race", escalation.Id, Alice, ct);
        HttpResponseMessage? first = null;
        api.AfterTheNextReadOf(escalation.Id, async () => first = await api.CloseAsync("tenant-close-race", escalation.Id, Alice, "true-positive", ct));

        using var second = await api.CloseAsync("tenant-close-race", escalation.Id, Alice, "false-positive", ct);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.Conflict), (first!.StatusCode, second.StatusCode));
        Assert.Contains("closed", (await second.Content.ReadFromJsonAsync<ProblemDetails>(ct))!.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("true-positive", Assert.Single(await api.ClosedMessagesAsync(escalation.Id, ct)).Outcome);
        first.Dispose();
    }

    [Fact]
    public async Task Only_the_analyst_who_claimed_the_escalation_closes_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-close-by-other", "bob@contoso.example", ct);
        using var unclaimed = await api.CloseAsync("tenant-close-by-other", escalation.Id, Alice, "true-positive", ct);
        using var claim = await api.ClaimAsync("tenant-close-by-other", escalation.Id, Alice, ct);

        using var byAnother = await api.CloseAsync("tenant-close-by-other", escalation.Id, Carol, "true-positive", ct);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (unclaimed.StatusCode, byAnother.StatusCode));
        Assert.Contains("claim", (await byAnother.Content.ReadFromJsonAsync<ProblemDetails>(ct))!.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Single(await api.OpenEscalationsAsync("tenant-close-by-other", ct));
    }

    [Fact]
    public async Task A_closed_escalation_is_not_closed_again_and_not_claimed()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-close-twice", "bob@contoso.example", ct);
        using var claim = await api.ClaimAsync("tenant-close-twice", escalation.Id, Alice, ct);
        using var first = await api.CloseAsync("tenant-close-twice", escalation.Id, Alice, "true-positive", ct);

        using var again = await api.CloseAsync("tenant-close-twice", escalation.Id, Alice, "false-positive", ct);
        using var lateClaim = await api.ClaimAsync("tenant-close-twice", escalation.Id, Carol, ct);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (again.StatusCode, lateClaim.StatusCode));
        Assert.Contains("closed", (await lateClaim.Content.ReadFromJsonAsync<ProblemDetails>(ct))!.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("true-positive", Assert.Single(await api.ClosedMessagesAsync(escalation.Id, ct)).Outcome);
    }

    [Fact]
    public async Task An_escalation_of_another_tenant_cannot_be_closed()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-close-owner", "bob@contoso.example", ct);
        using var claim = await api.ClaimAsync("tenant-close-owner", escalation.Id, Alice, ct);

        using var response = await api.CloseAsync("tenant-close-stranger", escalation.Id, Alice, "true-positive", ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Single(await api.OpenEscalationsAsync("tenant-close-owner", ct));
    }

    [Theory]
    [InlineData("tenant-close", Alice, "maybe")]
    [InlineData("tenant-close", " ", "true-positive")]
    [InlineData("%20", Alice, "true-positive")]
    public async Task Closing_names_a_tenant_an_analyst_and_an_outcome_the_api_knows(string tenantId, string analyst, string outcome)
    {
        using var response = await api.CloseAsync(tenantId, Guid.CreateVersion7(), analyst, outcome, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
