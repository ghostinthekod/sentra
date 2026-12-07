using Sentra.Contracts;

namespace Sentra.Tests.Response;

[Collection(ResponseWorkerTests.Name)]
public sealed class DuplicateAndFailureTests(ResponseWorkerFixture worker)
{
    [Fact]
    public async Task A_request_that_races_another_for_the_same_incident_adds_no_second_action()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = Request("tenant-raced", "device", "laptop-17");
        await worker.PublishAsync(request, ct);
        await worker.ActionsOnceAsync("tenant-raced", expected: 1, ct);

        worker.Staged.MissTheNextCheckFor(request.IncidentId);
        await worker.PublishAsync(request with { RequestedAt = request.RequestedAt.AddMinutes(5) }, ct);
        await worker.PublishAsync(Request("tenant-raced", "device", "laptop-17"), ct);

        var stored = await worker.ActionsOnceAsync("tenant-raced", expected: 2, ct);
        var first = Assert.Single(stored, action => action.IncidentId == request.IncidentId);
        Assert.Single(await worker.AnnouncementsAsync(first.Id, ct));
        Assert.Equal(0, await worker.CountDeadLettersAsync("tenant-raced", ct));

        // The first request, the one that saw nothing and was refused by the store, and its second attempt.
        Assert.Equal(3, worker.Staged.TimesChecked(request.IncidentId));
    }

    [Fact]
    public async Task The_same_incident_id_in_two_tenants_gets_an_action_in_each()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = Request("tenant-same-id-a", "device", "laptop-17");

        await worker.PublishAsync(request, ct);
        await worker.PublishAsync(request with { TenantId = new TenantId("tenant-same-id-b") }, ct);

        Assert.Equal(request.IncidentId, Assert.Single(await worker.ActionsOnceAsync("tenant-same-id-a", expected: 1, ct)).IncidentId);
        Assert.Equal(request.IncidentId, Assert.Single(await worker.ActionsOnceAsync("tenant-same-id-b", expected: 1, ct)).IncidentId);
    }

    [Fact]
    public async Task A_request_that_breaks_the_contract_is_set_aside_at_once_and_the_next_one_is_handled()
    {
        var ct = TestContext.Current.CancellationToken;
        var broken = Request("tenant-sent-a-server", "server", "srv-1");

        await worker.PublishAsync(broken, ct);
        await worker.PublishAsync(Request("tenant-sent-a-server", "device", "laptop-17"), ct);

        Assert.Equal("laptop-17", Assert.Single(await worker.ActionsOnceAsync("tenant-sent-a-server", expected: 1, ct)).TargetId);
        await worker.DeadLettersOnceAsync("tenant-sent-a-server", expected: 1, ct);
        Assert.Equal(1, worker.Staged.TimesChecked(broken.IncidentId));
    }

    [Fact]
    public async Task A_request_that_keeps_failing_is_tried_four_times_and_set_aside_and_the_next_one_is_handled()
    {
        var ct = TestContext.Current.CancellationToken;
        var failing = Request("tenant-store-away", "device", "laptop-17");
        worker.Staged.Break(failing.IncidentId);

        await worker.PublishAsync(failing, ct);
        await worker.PublishAsync(Request("tenant-store-away", "device", "laptop-17"), ct);

        Assert.NotEqual(failing.IncidentId, Assert.Single(await worker.ActionsOnceAsync("tenant-store-away", expected: 1, ct)).IncidentId);
        await worker.DeadLettersOnceAsync("tenant-store-away", expected: 1, ct);
        Assert.Equal(4, worker.Staged.TimesChecked(failing.IncidentId));
    }

    private static RequestResponseAction Request(string tenantId, string entityKind, string entityId) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), entityKind, entityId, 0.9, ["Most severe alert is critical"],
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
}
