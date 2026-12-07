using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sentra.Contracts;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>Puts a received alert into the incident it belongs to, opening one when there is none.</summary>
public sealed partial class AlertReceivedHandler(
    ITenantScope tenantScope,
    IIncidentRepository incidents,
    IIncidentsUnitOfWork unitOfWork,
    IOptions<IncidentGroupingOptions> grouping,
    IOptions<IncidentTriageOptions> triage,
    ILogger<AlertReceivedHandler> logger)
{
    public async Task Handle(AlertReceived received, CancellationToken ct)
    {
        var tenantId = received.ToDomainTenantId();
        tenantScope.Enter(tenantId);
        var entity = received.ToEntity();
        var alert = received.ToIncidentAlert();

        var incident = await incidents.FindOpenedAtOrBeforeAsync(tenantId, entity, alert.ReceivedAt, ct);
        if (incident?.TryAdd(alert) != true)
        {
            incident = Incident.Open(IncidentId.New(), tenantId, entity, alert, grouping.Value.Window);
            incidents.Add(incident);
        }

        await unitOfWork.CommitAsync([.. incident.ToMessagesForOtherModules(), .. incident.ToTriageIncident(triage.Value.SettleDelay)], ct);
        LogAlertInIncident(received.AlertId, incident.Id.Value, tenantId.Value);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Alert {AlertId} is in incident {IncidentId} of tenant {TenantId}")]
    private partial void LogAlertInIncident(Guid alertId, Guid incidentId, string tenantId);
}
