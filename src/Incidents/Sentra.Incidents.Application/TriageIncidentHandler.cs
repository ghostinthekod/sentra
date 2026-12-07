using Microsoft.Extensions.Logging;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>Triages an incident that has been quiet for the settle delay, and records the verdict.</summary>
public sealed partial class TriageIncidentHandler(
    ITenantScope tenantScope,
    IIncidentRepository incidents,
    ITriageEngine triage,
    IIncidentsUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<TriageIncidentHandler> logger)
{
    public async Task Handle(TriageIncident command, CancellationToken ct)
    {
        var tenantId = new TenantId(command.TenantId);
        tenantScope.Enter(tenantId);
        var incident = await incidents.FindAsync(tenantId, new IncidentId(command.IncidentId), ct);

        // More alerts joined since, these alerts already have their verdict, or the incident is resolved:
        // a newer TriageIncident is on its way, or none is needed.
        if (incident?.AwaitsTriageOf(command.AlertCount) != true)
        {
            return;
        }

        var outcome = await triage.JudgeAsync(incident, ct);
        incident.TryRecordVerdict(outcome.Verdict, outcome.Trail, outcome.DecidedBy, command.AlertCount, clock.GetUtcNow());
        await unitOfWork.CommitAsync([.. incident.ToMessagesForOtherModules()], ct);
        LogTriaged(command.IncidentId, command.TenantId, outcome.Verdict.Kind);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Incident {IncidentId} of tenant {TenantId} triaged as {Verdict}")]
    private partial void LogTriaged(Guid incidentId, string tenantId, VerdictKind verdict);
}
