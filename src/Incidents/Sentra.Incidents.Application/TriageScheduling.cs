using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>The rule that an incident is triaged once it has gone a settle delay without a new alert.</summary>
internal static class TriageScheduling
{
    /// <summary>The command to triage after the settle delay, when the incident just gained an alert; nothing otherwise.</summary>
    public static IEnumerable<OutgoingMessage> ToTriageIncident(this Incident incident, TimeSpan settleDelay) =>
        incident.DomainEvents.Any(raised => raised is IncidentOpened or AlertJoinedIncident)
            ? [OutgoingMessage.ToThisModuleAfter(new TriageIncident(incident.TenantId.Value, incident.Id.Value, incident.Alerts.Count), settleDelay)]
            : [];
}
