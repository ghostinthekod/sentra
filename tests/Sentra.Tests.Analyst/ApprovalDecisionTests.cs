using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class ApprovalDecisionTests(AnalystApi api)
{
    private const string Alice = "alice@sentra.example";
    private const string Carol = "carol@sentra.example";

    [Fact]
    public async Task Approving_takes_the_action_off_the_list_and_publishes_the_decision()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-approve", "laptop-17", ct);
        var before = DateTimeOffset.UtcNow;

        using var response = await api.ApproveAsync("tenant-approve", held.Id, Alice, ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await api.ActionsAwaitingApprovalAsync("tenant-approve", ct));
        var decided = Assert.Single(await api.DecisionsAsync(held.Id, ct));
        Assert.Equal(("tenant-approve", held.Id, ApprovalDecisions.Approved, Alice), (decided.TenantId.Value, decided.ActionId, decided.Decision, decided.DecidedBy));
        Assert.InRange(decided.DecidedAt, before.AddSeconds(-1), DateTimeOffset.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task Rejecting_takes_the_action_off_the_list_and_publishes_the_rejection()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-reject", "laptop-17", ct);

        using var response = await api.RejectAsync("tenant-reject", held.Id, Alice, ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await api.ActionsAwaitingApprovalAsync("tenant-reject", ct));
        Assert.Equal(ApprovalDecisions.Rejected, Assert.Single(await api.DecisionsAsync(held.Id, ct)).Decision);
    }

    [Fact]
    public async Task A_second_decision_is_refused_with_what_was_decided_and_by_whom()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-second-decision", "laptop-17", ct);
        using var first = await api.ApproveAsync("tenant-second-decision", held.Id, Alice, ct);

        using var second = await api.RejectAsync("tenant-second-decision", held.Id, Carol, ct);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = (await second.Content.ReadFromJsonAsync<ProblemDetails>(ct))!;
        Assert.Equal($"This response action was already approved by {Alice}.", problem.Detail);
        Assert.Equal(ApprovalDecisions.Approved, Assert.Single(await api.DecisionsAsync(held.Id, ct)).Decision);
    }

    [Fact]
    public async Task Of_two_decisions_at_the_same_moment_one_wins_and_only_it_is_published()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-decision-race", "laptop-17", ct);
        HttpResponseMessage? first = null;
        api.AfterTheNextReadOf(held.Id, async () => first = await api.RejectAsync("tenant-decision-race", held.Id, Carol, ct));

        using var second = await api.ApproveAsync("tenant-decision-race", held.Id, Alice, ct);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.Conflict), (first!.StatusCode, second.StatusCode));
        Assert.Contains($"rejected by {Carol}", (await second.Content.ReadFromJsonAsync<ProblemDetails>(ct))!.Detail, StringComparison.Ordinal);
        Assert.Equal(ApprovalDecisions.Rejected, Assert.Single(await api.DecisionsAsync(held.Id, ct)).Decision);
        first.Dispose();
    }

    [Fact]
    public async Task Another_tenants_held_action_looks_like_none_and_keeps_waiting()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-owns-action", "laptop-17", ct);

        using var intruder = await api.ApproveAsync("tenant-intrudes", held.Id, Alice, ct);
        using var unknown = await api.ApproveAsync("tenant-owns-action", Guid.CreateVersion7(), Alice, ct);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (intruder.StatusCode, unknown.StatusCode));
        Assert.Single(await api.ActionsAwaitingApprovalAsync("tenant-owns-action", ct));
    }

    [Fact]
    public async Task A_decision_names_its_tenant()
    {
        using var response = await api.ApproveAsync("%20", Guid.CreateVersion7(), Alice, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task A_decision_needs_an_analyst_the_sign_in_names(string blank)
    {
        var ct = TestContext.Current.CancellationToken;

        using var approve = await api.ApproveAsync("tenant-blank-analyst", Guid.CreateVersion7(), blank, ct);
        using var reject = await api.RejectAsync("tenant-blank-analyst", Guid.CreateVersion7(), blank, ct);

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (approve.StatusCode, reject.StatusCode));
    }
}
