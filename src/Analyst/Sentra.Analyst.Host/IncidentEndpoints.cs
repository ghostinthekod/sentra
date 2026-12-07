using Microsoft.AspNetCore.Http.HttpResults;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>An incident as the API gives it to the web app, in the list and through the hub.</summary>
internal sealed record IncidentResponse(
    Guid Id, string EntityKind, string EntityId, string State, string? Verdict, double? Confidence, string? Outcome,
    DateTimeOffset OpenedAt, DateTimeOffset ChangedAt)
{
    public static IncidentResponse Of(ListedIncident incident) =>
        new(
            incident.Id, IncidentText.Of(incident.EntityKind), incident.EntityId, IncidentText.Of(incident.State),
            IncidentText.Of(incident.Verdict), incident.Confidence, OutcomeText.Of(incident.Outcome), incident.OpenedAt, incident.ChangedAt);
}

/// <summary>An alert of an incident, as the incident's detail shows it.</summary>
internal sealed record IncidentAlertResponse(Guid AlertId, string Title, string Severity, DateTimeOffset OccurredAt);

/// <summary>One lookup of the triage agent: the tool it called, what it asked, and what it was told.</summary>
internal sealed record LookupResponse(string Tool, string Input, string Result);

/// <summary>An incident's detail as the API gives it to the web app. <paramref name="DecidedBy"/> is agent, rules, or null when not known.</summary>
internal sealed record IncidentDetailResponse(
    IncidentResponse Incident, IncidentAlertResponse[] Alerts, string[] Reasons, LookupResponse[] Trail, string? DecidedBy)
{
    public static IncidentDetailResponse Of(IncidentDetail detail) =>
        new(
            IncidentResponse.Of(detail.Listed),
            [.. detail.Alerts.Select(alert => new IncidentAlertResponse(alert.AlertId, alert.Title, alert.Severity, alert.OccurredAt))],
            [.. detail.Reasons],
            [.. detail.Trail.Select(lookup => new LookupResponse(lookup.Tool, lookup.Input, lookup.Result))],
            IncidentText.Of(detail.DecidedBy));
}

internal static class IncidentEndpoints
{
    public static IEndpointRouteBuilder MapIncidentEndpoints(this IEndpointRouteBuilder routes)
    {
        var incidents = routes.MapGroup("/tenants/{tenantId}/incidents");
        incidents.MapGet("/", ListAsync).WithName("ListIncidents");
        incidents.MapGet("/{incidentId:guid}", FindAsync).WithName("FindIncident");
        return routes;
    }

    private static async Task<Results<Ok<IncidentResponse[]>, ValidationProblem>> ListAsync(
        string tenantId, ITenantScope tenantScope, IIncidentList incidentList, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var tenant = new TenantId(tenantId);
        tenantScope.Enter(tenant);
        var listed = await incidentList.OfTenantAsync(tenant, ct);
        return TypedResults.Ok(listed.Select(IncidentResponse.Of).ToArray());
    }

    private static async Task<Results<Ok<IncidentDetailResponse>, NotFound, ValidationProblem>> FindAsync(
        string tenantId, Guid incidentId, ITenantScope tenantScope, IIncidentDetail incidentDetail, CancellationToken ct)
    {
        var errors = RequestRules.Broken(tenantId);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var tenant = new TenantId(tenantId);
        tenantScope.Enter(tenant);
        return await incidentDetail.FindAsync(tenant, new IncidentId(incidentId), ct) is { } detail
            ? TypedResults.Ok(IncidentDetailResponse.Of(detail))
            : TypedResults.NotFound();
    }
}
