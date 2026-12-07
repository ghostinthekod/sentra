using System.Collections.Concurrent;
using System.Net.Http.Json;
using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

/// <summary>A held response action as the API lists it and as the approvals hub pushes it.</summary>
public sealed record ListedHeldAction(
    Guid Id, Guid IncidentId, string Action, string EntityKind, string EntityId, string Reason, DateTimeOffset HeldAt,
    DateTimeOffset? ApprovalDeadline, string Status, string? DecidedBy);

/// <summary>Every decision of an analyst that reached the topic, duplicates included.</summary>
public sealed class DecidedApprovals
{
    private readonly ConcurrentQueue<ApprovalDecided> _decided = new();

    public void Add(ApprovalDecided decided) => _decided.Enqueue(decided);

    public IReadOnlyList<ApprovalDecided> Of(Guid actionId) => [.. _decided.Where(decided => decided.ActionId == actionId)];
}

public sealed class ApprovalDecidedHandler(DecidedApprovals decided)
{
    public void Handle(ApprovalDecided message) => decided.Add(message);
}

/// <summary>What the tests do with held response actions, as the Response Worker and the web app do it.</summary>
internal static class ApprovalApi
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    /// <summary>Long enough for a message that must never come to show up.</summary>
    public static readonly TimeSpan TimeForALateDuplicate = TimeSpan.FromSeconds(3);

    public static ResponseActionHeld Held(string tenantId, string deviceId, DateTimeOffset heldAt) =>
        new(
            new TenantId(tenantId), Guid.CreateVersion7(), Guid.CreateVersion7(), ResponseActions.IsolateDevice, "device", deviceId,
            "The tenant's guardrail policy holds isolating a device for an analyst's approval.", heldAt, heldAt.AddHours(1));

    public static Task AnnounceAsync(this AnalystApi api, ResponseActionHeld held, CancellationToken ct) =>
        api.PublishAsync(held, held.TenantId, held.EntityKind, held.EntityId, ct);

    /// <summary>Announces, as the Response Worker does, that this held action expired with no decision.</summary>
    public static Task AnnounceExpiryAsync(this AnalystApi api, string tenantId, ListedHeldAction held, CancellationToken ct)
    {
        var expired = new ResponseActionExpired(
            new TenantId(tenantId), held.Id, held.IncidentId, held.Action, held.EntityKind, held.EntityId, DateTimeOffset.UtcNow);
        return api.PublishAsync(expired, expired.TenantId, expired.EntityKind, expired.EntityId, ct);
    }

    /// <summary>Connects to the approvals hub as a browser does and watches one tenant's held actions.</summary>
    public static Task<HubWatcher<ListedHeldAction>> WatchApprovalsAsync(this AnalystApi api, string tenantId, CancellationToken ct) =>
        HubWatcher<ListedHeldAction>.WatchAsync(api, "/hubs/approvals", WebAppHubMessages.Approvals, tenantId, ct);

    public static async Task<IReadOnlyList<ListedHeldAction>> ActionsAwaitingApprovalAsync(this AnalystApi api, string tenantId, CancellationToken ct) =>
        (await api.Client.GetFromJsonAsync<List<ListedHeldAction>>($"/tenants/{tenantId}/response-actions", ct))!;

    /// <summary>Asks the API for the tenant's actions awaiting approval until there are this many.</summary>
    public static async Task<IReadOnlyList<ListedHeldAction>> ActionsAwaitingApprovalOnceAsync(
        this AnalystApi api, string tenantId, int expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < deadline)
        {
            var listed = await api.ActionsAwaitingApprovalAsync(tenantId, ct);
            if (listed.Count == expected)
            {
                return listed;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"{tenantId} did not have {expected} action(s) awaiting approval after a minute.");
    }

    /// <summary>Announces a held action on this device, waits until the API lists it, and returns it as listed.</summary>
    public static async Task<ListedHeldAction> AHeldActionAsync(this AnalystApi api, string tenantId, string deviceId, CancellationToken ct)
    {
        var held = Held(tenantId, deviceId, DateTimeOffset.UtcNow);
        await api.AnnounceAsync(held, ct);
        var deadline = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < deadline)
        {
            var listed = (await api.ActionsAwaitingApprovalAsync(tenantId, ct)).SingleOrDefault(action => action.Id == held.ActionId);
            if (listed is not null)
            {
                return listed;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"The held action on {deviceId} was not listed after a minute.");
    }

    public static Task<HttpResponseMessage> ApproveAsync(this AnalystApi api, string tenantId, Guid actionId, string analyst, CancellationToken ct) =>
        api.PostAsAsync(analyst, tenantId, $"/tenants/{tenantId}/response-actions/{actionId}/approve", new { }, ct);

    public static Task<HttpResponseMessage> RejectAsync(this AnalystApi api, string tenantId, Guid actionId, string analyst, CancellationToken ct) =>
        api.PostAsAsync(analyst, tenantId, $"/tenants/{tenantId}/response-actions/{actionId}/reject", new { }, ct);

    /// <summary>
    /// Every decision on this action that reached the topic. Waits for the first, then long enough for a second one,
    /// which there must never be, to show up.
    /// </summary>
    public static async Task<IReadOnlyList<ApprovalDecided>> DecisionsAsync(this AnalystApi api, Guid actionId, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (api.Decided.Of(actionId).Count == 0)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"No decision on response action {actionId} after a minute.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        await Task.Delay(TimeForALateDuplicate, ct);
        return api.Decided.Of(actionId);
    }
}
