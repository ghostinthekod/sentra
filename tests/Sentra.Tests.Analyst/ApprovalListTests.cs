namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class ApprovalListTests(AnalystApi api)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_held_action_appears_in_its_tenants_list_of_actions_awaiting_approval()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = ApprovalApi.Held("tenant-held", "laptop-17", Nine);

        await api.AnnounceAsync(held, ct);

        var listed = Assert.Single(await api.ActionsAwaitingApprovalOnceAsync("tenant-held", expected: 1, ct));
        Assert.Equal(
            new ListedHeldAction(
                held.ActionId, held.IncidentId, "isolate-device", "device", "laptop-17", held.Reason, Nine, Nine.AddHours(1), "awaiting-approval",
                DecidedBy: null),
            listed);
    }

    [Fact]
    public async Task An_action_announced_without_a_deadline_is_listed_without_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = ApprovalApi.Held("tenant-held-no-deadline", "laptop-17", Nine) with { ApprovalDeadline = null };

        await api.AnnounceAsync(held, ct);

        var listed = Assert.Single(await api.ActionsAwaitingApprovalOnceAsync("tenant-held-no-deadline", expected: 1, ct));
        Assert.Null(listed.ApprovalDeadline);
    }

    [Fact]
    public async Task A_held_action_of_one_tenant_never_appears_in_another_tenants_list()
    {
        var ct = TestContext.Current.CancellationToken;
        await api.AnnounceAsync(ApprovalApi.Held("tenant-holding-one", "laptop-17", Nine), ct);
        await api.ActionsAwaitingApprovalOnceAsync("tenant-holding-one", expected: 1, ct);

        Assert.Empty(await api.ActionsAwaitingApprovalAsync("tenant-holding-none", ct));
    }

    [Fact]
    public async Task A_held_action_announced_twice_is_listed_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = ApprovalApi.Held("tenant-held-twice", "laptop-17", Nine);
        await api.AnnounceAsync(held, ct);
        await api.AnnounceAsync(held, ct);

        // Messages about one entity are handled in order: once this later action is listed, both of the above have been handled.
        await api.AnnounceAsync(ApprovalApi.Held("tenant-held-twice", "laptop-17", Nine.AddMinutes(10)), ct);

        var listed = await api.ActionsAwaitingApprovalOnceAsync("tenant-held-twice", expected: 2, ct);
        Assert.Single(listed, action => action.Id == held.ActionId);
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-held-twice", ct));
    }

    [Fact]
    public async Task Of_two_announcements_of_one_held_action_handled_at_the_same_moment_one_is_stored_and_nothing_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = ApprovalApi.Held("tenant-held-raced", "laptop-17", Nine);
        await api.AnnounceAsync(held, ct);
        await api.ActionsAwaitingApprovalOnceAsync("tenant-held-raced", expected: 1, ct);

        api.MissTheNextCheckFor(held.ActionId);
        await api.AnnounceAsync(held, ct);
        await api.AnnounceAsync(ApprovalApi.Held("tenant-held-raced", "laptop-17", Nine.AddMinutes(10)), ct);

        var listed = await api.ActionsAwaitingApprovalOnceAsync("tenant-held-raced", expected: 2, ct);
        Assert.Single(listed, action => action.Id == held.ActionId);
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-held-raced", ct));
    }

    [Fact]
    public async Task A_held_action_that_disables_a_user_is_listed_as_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = ApprovalApi.Held("tenant-holds-a-user", "bob@contoso.example", Nine) with { Action = "disable-user", EntityKind = "user" };

        await api.AnnounceAsync(held, ct);

        var listed = Assert.Single(await api.ActionsAwaitingApprovalOnceAsync("tenant-holds-a-user", expected: 1, ct));
        Assert.Equal(("disable-user", "user", "bob@contoso.example"), (listed.Action, listed.EntityKind, listed.EntityId));
    }

    [Fact]
    public async Task A_held_action_of_a_kind_the_api_does_not_know_is_set_aside_and_not_listed()
    {
        var ct = TestContext.Current.CancellationToken;
        await api.AnnounceAsync(ApprovalApi.Held("tenant-odd-action", "laptop-17", Nine) with { Action = "wipe-device" }, ct);

        // Handled in order: once this later action is listed, the odd one has been dealt with.
        await api.AnnounceAsync(ApprovalApi.Held("tenant-odd-action", "laptop-17", Nine.AddMinutes(10)), ct);

        Assert.Single(await api.ActionsAwaitingApprovalOnceAsync("tenant-odd-action", expected: 1, ct));
        Assert.Equal(1, await api.CountDeadLettersAsync("tenant-odd-action", ct));
    }

    [Fact]
    public async Task Actions_awaiting_approval_are_listed_longest_waiting_first()
    {
        var ct = TestContext.Current.CancellationToken;
        await api.AnnounceAsync(ApprovalApi.Held("tenant-waiting", "laptop-1", Nine.AddMinutes(20)), ct);
        await api.AnnounceAsync(ApprovalApi.Held("tenant-waiting", "laptop-2", Nine), ct);
        await api.AnnounceAsync(ApprovalApi.Held("tenant-waiting", "laptop-3", Nine.AddMinutes(10)), ct);

        var listed = await api.ActionsAwaitingApprovalOnceAsync("tenant-waiting", expected: 3, ct);

        Assert.Equal(["laptop-2", "laptop-3", "laptop-1"], listed.Select(action => action.EntityId));
    }

    [Fact]
    public async Task A_blank_tenant_is_answered_as_a_wrong_request()
    {
        using var response = await api.Client.GetAsync(new Uri("/tenants/%20/response-actions", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }
}
