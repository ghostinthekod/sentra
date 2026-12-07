using System.Text.Json;
using Microsoft.Extensions.AI;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Triage;

/// <summary>
/// The tool with which the agent looks up earlier incidents about the entity of the incident it is judging.
/// Made per incident, with tenant and entity fixed by our code: the model can ask about nobody else (ADR 0004).
/// </summary>
internal sealed class PastIncidentLookup(IIncidentHistory pastIncidents, Incident incident, LookupBudget budget)
{
    public const string ToolName = "GetPastIncidents";

    public AIFunction AsTool() => AIFunctionFactory.Create(
        GetPastIncidentsAsync, ToolName,
        "Looks up earlier incidents about the same user or device as this incident, newest first, each with its verdict. Read-only. "
        + "Use it to tell a first occurrence from a repeat.");

    private Task<string> GetPastIncidentsAsync(CancellationToken ct) =>
        budget.SpendAsync(ToolName, "{}", LookUpAsync, ct);

    private async Task<string> LookUpAsync(CancellationToken ct)
    {
        // Incidents are told apart by when they opened, so earlier means opened before this one. That also leaves this one out.
        var found = await pastIncidents.EarlierAsync(incident.TenantId, incident.Entity, incident.OpenedAt, ct);
        return JsonSerializer.Serialize(found.Select(Described));
    }

    private static object Described(PastIncident past) => new
    {
        openedAt = past.OpenedAt,
        status = EnumText.Lower(past.Status),
        verdict = past.Verdict is { } verdict ? EnumText.Lower(verdict) : null,
        alerts = past.AlertTitles,
    };
}
