using Sentra.Analyst.Domain;
using Sentra.Contracts;
using TenantId = Sentra.Analyst.Domain.TenantId;

namespace Sentra.Analyst.Application;

/// <summary>
/// Keeps this module's record of an incident, which the incident list and the incident's detail show,
/// in step with what the Incidents module announces about it (ADR 0018, ADR 0020).
/// </summary>
public sealed class IncidentFactsHandler(
    ITenantScope tenantScope, IIncidentRepository incidents, IAnalystUnitOfWork unitOfWork, IncidentListAnnouncer announcer)
{
    public Task Handle(IncidentOpened opened, CancellationToken ct) =>
        ApplyAsync(IncidentFact.IncidentOpened, opened.ToIncident(), static _ => false, ct);

    public Task Handle(AlertJoinedIncident joined, CancellationToken ct)
    {
        var alert = joined.ToIncidentAlert();
        return ApplyAsync(IncidentFact.AlertJoinedIncident, joined.ToIncident(), incident => incident.AddAlert(alert), ct);
    }

    public Task Handle(IncidentTriaged triaged, CancellationToken ct)
    {
        var triage = triaged.ToTriage();
        return ApplyAsync(IncidentFact.IncidentTriaged, triaged.ToIncident(), incident => incident.RecordTriage(triage), ct);
    }

    public Task Handle(IncidentAutoResolved resolved, CancellationToken ct) =>
        ApplyAsync(IncidentFact.IncidentAutoResolved, resolved.ToIncident(), incident => incident.MarkAutoResolved(resolved.ResolvedAt), ct);

    // The fact carries enough to list an incident whose opening this module never saw, so it is listed from here on.
    // A fact that changes nothing, such as one delivered twice, is neither stored nor told.
    private async Task ApplyAsync(IncidentFact fact, Incident asTheFactTellsIt, Func<Incident, bool> change, CancellationToken ct)
    {
        var (tenantId, id) = (asTheFactTellsIt.TenantId, asTheFactTellsIt.Id);
        tenantScope.Enter(tenantId);
        var known = await incidents.FindAsync(tenantId, id, ct);
        var incident = known ?? asTheFactTellsIt;
        if (known is null)
        {
            incidents.Add(incident);
        }

        if (change(incident) || known is null)
        {
            await unitOfWork.CommitAsync(ct);
            await announcer.AnnounceAsync(tenantId, id, fact, ct);
        }
    }
}
