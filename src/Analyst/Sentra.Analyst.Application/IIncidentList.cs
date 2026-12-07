using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>Where an incident stands, as the incident list shows it.</summary>
public enum IncidentState
{
    /// <summary>Not auto-resolved and not handed to an analyst: it waits for triage, or its response action is under way.</summary>
    Open,

    /// <summary>A benign verdict closed it without a human.</summary>
    AutoResolved,

    /// <summary>Handed to an analyst, whose escalation waits for an outcome.</summary>
    Escalated,

    /// <summary>An analyst closed its escalation with an outcome.</summary>
    Closed,
}

/// <summary>An incident as a person reads it in the incident list: what this module keeps of it, and its escalation if it has one.</summary>
public sealed record ListedIncident(
    Guid Id, EntityKind EntityKind, string EntityId, IncidentState State, Verdict? Verdict, double? Confidence, EscalationOutcome? Outcome,
    DateTimeOffset OpenedAt, DateTimeOffset ChangedAt)
{
    public static ListedIncident Of(Incident incident, Escalation? escalation) =>
        new(
            incident.Id.Value, incident.Entity.Kind, incident.Entity.Id, StateOf(incident, escalation), incident.Verdict, incident.Confidence,
            escalation?.Outcome, incident.OpenedAt, LastChangeOf(incident, escalation));

    private static IncidentState StateOf(Incident incident, Escalation? escalation) => escalation switch
    {
        { Status: EscalationStatus.Closed } => IncidentState.Closed,
        not null => IncidentState.Escalated,
        _ => incident.AutoResolvedAt is null ? IncidentState.Open : IncidentState.AutoResolved,
    };

    private static DateTimeOffset LastChangeOf(Incident incident, Escalation? escalation)
    {
        var escalationChangedAt = escalation?.ClosedAt ?? escalation?.EscalatedAt ?? incident.ChangedAt;
        return escalationChangedAt > incident.ChangedAt ? escalationChangedAt : incident.ChangedAt;
    }
}

/// <summary>The incident list of a tenant.</summary>
public interface IIncidentList
{
    /// <summary>How many incidents the list shows at most: the newest.</summary>
    const int Length = 100;

    /// <summary>The tenant's newest incidents, newest first. Only those of the tenant.</summary>
    Task<IReadOnlyList<ListedIncident>> OfTenantAsync(TenantId tenantId, CancellationToken ct);

    /// <summary>One incident as listed. Null when the module has not heard of it.</summary>
    Task<ListedIncident?> FindAsync(TenantId tenantId, IncidentId id, CancellationToken ct);
}
