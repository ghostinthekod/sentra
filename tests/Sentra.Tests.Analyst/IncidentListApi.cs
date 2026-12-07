using System.Collections.Concurrent;
using System.Net.Http.Json;
using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

/// <summary>An incident as the API lists it and as the hub pushes it.</summary>
public sealed record ListedIncident(
    Guid Id, string EntityKind, string EntityId, string State, string? Verdict, double? Confidence, string? Outcome,
    DateTimeOffset OpenedAt, DateTimeOffset ChangedAt);

/// <summary>An incident's detail as the API gives it.</summary>
public sealed record IncidentDetail(
    ListedIncident Incident, List<DetailAlert> Alerts, List<string> Reasons, List<Lookup> Trail, string? DecidedBy);

public sealed record DetailAlert(Guid AlertId, string Title, string Severity, DateTimeOffset OccurredAt);

/// <summary>What the tests do with the incident list, as the Pipeline Worker and the web app do it.</summary>
internal static class IncidentListApi
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    public static IncidentOpened Opened(string tenantId, string userId, DateTimeOffset at) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), "user", userId, Guid.CreateVersion7(), at, at.AddMinutes(30));

    public static IncidentTriaged Triaged(this IncidentOpened opened, string verdict, double confidence, DateTimeOffset at) =>
        new(opened.TenantId, opened.IncidentId, opened.EntityKind, opened.EntityId, verdict, confidence, ["A reason"], at);

    public static AlertJoinedIncident Joined(this IncidentOpened opened, string title, string severity, DateTimeOffset occurredAt) =>
        new(opened.TenantId, opened.IncidentId, opened.EntityKind, opened.EntityId, Guid.CreateVersion7(), title, severity, occurredAt);

    public static IncidentAutoResolved AutoResolved(this IncidentOpened opened, DateTimeOffset at) =>
        new(opened.TenantId, opened.IncidentId, opened.EntityKind, opened.EntityId, at);

    public static IncidentEscalated Escalated(this IncidentOpened opened, DateTimeOffset at) =>
        new(opened.TenantId, opened.IncidentId, opened.EntityKind, opened.EntityId, 0.6, ["A reason"], at);

    /// <summary>Publishes facts about one incident's entity as the Pipeline Worker does, in this order.</summary>
    public static async Task TellAsync(this AnalystApi api, IncidentOpened about, CancellationToken ct, params object[] facts)
    {
        foreach (var fact in facts)
        {
            await api.PublishAsync(fact, about.TenantId, about.EntityKind, about.EntityId, ct);
        }
    }

    public static async Task<IReadOnlyList<ListedIncident>> IncidentsAsync(this AnalystApi api, string tenantId, CancellationToken ct) =>
        (await api.Client.GetFromJsonAsync<List<ListedIncident>>($"/tenants/{tenantId}/incidents", ct))!;

    /// <summary>Asks the API for the tenant's incidents until this one is listed the way the test expects, and returns it.</summary>
    public static async Task<ListedIncident> IncidentOnceAsync(
        this AnalystApi api, string tenantId, Guid incidentId, Func<ListedIncident, bool> expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < deadline)
        {
            var listed = (await api.IncidentsAsync(tenantId, ct)).SingleOrDefault(incident => incident.Id == incidentId);
            if (listed is not null && expected(listed))
            {
                return listed;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"Incident {incidentId} of {tenantId} was not listed as expected after a minute.");
    }

    /// <summary>The detail of one incident, or null when the API answers that the tenant has no such incident.</summary>
    public static async Task<IncidentDetail?> DetailAsync(this AnalystApi api, string tenantId, Guid incidentId, CancellationToken ct)
    {
        using var response = await api.Client.GetAsync(new Uri($"/tenants/{tenantId}/incidents/{incidentId}", UriKind.Relative), ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<IncidentDetail>(ct);
    }

    /// <summary>Asks the API for an incident's detail until it is as the test expects, and returns it.</summary>
    public static async Task<IncidentDetail> DetailOnceAsync(
        this AnalystApi api, string tenantId, Guid incidentId, Func<IncidentDetail, bool> expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < deadline)
        {
            if (await api.DetailAsync(tenantId, incidentId, ct) is { } detail && expected(detail))
            {
                return detail;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"The detail of incident {incidentId} of {tenantId} was not as expected after a minute.");
    }

    /// <summary>Connects to the incidents hub as a browser does and watches one tenant's incidents.</summary>
    public static Task<HubWatcher<ListedIncident>> WatchAsync(this AnalystApi api, string tenantId, CancellationToken ct) =>
        HubWatcher<ListedIncident>.WatchAsync(api, "/hubs/incidents", WebAppHubMessages.Incidents, tenantId, ct);

    /// <summary>As <see cref="WatchAsync(AnalystApi, string, CancellationToken)"/>, for an analyst who works on several tenants.</summary>
    public static Task<HubWatcher<ListedIncident>> WatchAsync(
        this AnalystApi api, string[] tenantsOfTheAnalyst, string tenantId, CancellationToken ct) =>
        HubWatcher<ListedIncident>.WatchAsync(api, "/hubs/incidents", WebAppHubMessages.Incidents, tenantsOfTheAnalyst, tenantId, ct);
}
