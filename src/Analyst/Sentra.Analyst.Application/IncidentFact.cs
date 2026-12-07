namespace Sentra.Analyst.Application;

/// <summary>The fact that changed an incident as this module keeps it, named as the fact is named between modules.</summary>
public enum IncidentFact
{
    IncidentOpened,
    AlertJoinedIncident,
    IncidentTriaged,
    IncidentAutoResolved,
    IncidentEscalated,
    EscalationClosed,
}
