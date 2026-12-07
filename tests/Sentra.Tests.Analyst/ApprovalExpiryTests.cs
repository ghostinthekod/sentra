using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class ApprovalExpiryTests(AnalystApi api)
{
    private const string Alice = "alice@sentra.example";
    private const string Carol = "carol@sentra.example";
    private const string ExpiredDetail = "This response action expired and can no longer be decided on.";

    [Fact]
    public async Task An_expired_action_leaves_the_list_of_actions_awaiting_approval()
    {
        var ct = TestContext.Current.CancellationToken;
        var expiring = await api.AHeldActionAsync("tenant-expiry-list", "laptop-17", ct);
        var waiting = await api.AHeldActionAsync("tenant-expiry-list", "laptop-18", ct);

        await api.AnnounceExpiryAsync("tenant-expiry-list", expiring, ct);

        Assert.Equal(waiting.Id, Assert.Single(await api.ActionsAwaitingApprovalOnceAsync("tenant-expiry-list", expected: 1, ct)).Id);
    }

    [Fact]
    public async Task A_decision_on_an_expired_action_is_refused_and_not_published()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-expiry-decide", "laptop-17", ct);
        await api.AnnounceExpiryAsync("tenant-expiry-decide", held, ct);
        await api.ActionsAwaitingApprovalOnceAsync("tenant-expiry-decide", expected: 0, ct);

        using var response = await api.ApproveAsync("tenant-expiry-decide", held.Id, Alice, ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ProblemDetails>(ct))!;
        Assert.Equal("Response action expired", problem.Title);
        Assert.Equal(ExpiredDetail, problem.Detail);
        await Task.Delay(ApprovalApi.TimeForALateDuplicate, ct);
        Assert.Empty(api.Decided.Of(held.Id));
    }

    [Fact]
    public async Task An_expiry_announced_twice_is_taken_once_and_sets_nothing_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-expiry-twice", "laptop-17", ct);

        await api.AnnounceExpiryAsync("tenant-expiry-twice", held, ct);
        await api.AnnounceExpiryAsync("tenant-expiry-twice", held, ct);

        // Messages about one entity are handled in order: once this later action is listed, both expiries have been handled.
        await api.AHeldActionAsync("tenant-expiry-twice", "laptop-17", ct);
        Assert.Single(await api.ActionsAwaitingApprovalAsync("tenant-expiry-twice", ct));
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-expiry-twice", ct));
    }

    [Fact]
    public async Task An_expiry_arriving_after_a_decision_here_stands_and_a_further_decision_is_refused_as_expired()
    {
        // The analyst's decision reached the Response Worker after its timeout, so the worker announces the expiry.
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-expiry-after-decision", "laptop-17", ct);
        using var approved = await api.ApproveAsync("tenant-expiry-after-decision", held.Id, Alice, ct);
        await api.AnnounceExpiryAsync("tenant-expiry-after-decision", held, ct);

        // Messages about one entity are handled in order: once this later action is listed, the expiry has been handled.
        await api.AHeldActionAsync("tenant-expiry-after-decision", "laptop-17", ct);
        using var second = await api.RejectAsync("tenant-expiry-after-decision", held.Id, Carol, ct);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.Conflict), (approved.StatusCode, second.StatusCode));
        Assert.Equal(ExpiredDetail, (await second.Content.ReadFromJsonAsync<ProblemDetails>(ct))!.Detail);
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-expiry-after-decision", ct));
    }

    [Fact]
    public async Task A_decision_that_loses_its_save_to_an_expiry_is_refused_as_expired_and_not_published()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-expiry-race", "laptop-17", ct);
        api.AfterTheNextReadOf(held.Id, () => api.ExpireBehindTheApisBackAsync(held.Id, ct));

        using var response = await api.ApproveAsync("tenant-expiry-race", held.Id, Alice, ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ExpiredDetail, (await response.Content.ReadFromJsonAsync<ProblemDetails>(ct))!.Detail);
        Assert.Empty(await api.ActionsAwaitingApprovalAsync("tenant-expiry-race", ct));
        await Task.Delay(ApprovalApi.TimeForALateDuplicate, ct);
        Assert.Empty(api.Decided.Of(held.Id));
    }

    [Fact]
    public async Task An_expiry_of_an_action_this_module_does_not_hold_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var unknown = new ListedHeldAction(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "isolate-device", "device", "laptop-17", "Never announced as held.", DateTimeOffset.UtcNow,
            ApprovalDeadline: null, "awaiting-approval", DecidedBy: null);

        await api.AnnounceExpiryAsync("tenant-expiry-unknown", unknown, ct);

        await api.DeadLettersOnceAsync("tenant-expiry-unknown", expected: 1, ct);
        Assert.Empty(await api.ActionsAwaitingApprovalAsync("tenant-expiry-unknown", ct));
    }
}
