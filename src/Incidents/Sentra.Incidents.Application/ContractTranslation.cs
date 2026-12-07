using Sentra.Contracts;
using Sentra.Incidents.Domain;
using Domain = Sentra.Incidents.Domain;
using Messages = Sentra.Contracts;

namespace Sentra.Incidents.Application;

/// <summary>The one place where this module's domain types and the messages between modules meet (ADR 0009).</summary>
internal static class ContractTranslation
{
    private const string UserKind = "user";
    private const string DeviceKind = "device";

    public static Domain.TenantId ToDomainTenantId(this AlertReceived received) => new(received.TenantId.Value);

    public static Entity ToEntity(this AlertReceived received) => new(ToEntityKind(received.EntityKind), received.EntityId);

    public static IncidentAlert ToIncidentAlert(this AlertReceived received) =>
        new(new AlertId(received.AlertId), received.Title, ToSeverity(received.Severity), received.OccurredAt, received.ReceivedAt);

    /// <summary>The messages to other modules that the incident's events stand for.</summary>
    public static IEnumerable<OutgoingMessage> ToMessagesForOtherModules(this Incident incident) =>
        incident.DomainEvents.Select(raised => ToOtherModules(raised, incident));

    // The events of an alert that joined and of a triage name what happened; what the message says beyond that
    // (the alert's content, the trail, who decided) is read from the incident, which holds it as of this change.
    private static OutgoingMessage ToOtherModules(IDomainEvent raised, Incident incident) => raised switch
    {
        Domain.IncidentOpened opened => ToOtherModules(opened),
        Domain.AlertJoinedIncident joined => ToOtherModules(joined, incident),
        _ => AfterTriage(raised, incident),
    };

    private static OutgoingMessage AfterTriage(IDomainEvent raised, Incident incident) => raised switch
    {
        Domain.IncidentTriaged triaged => ToOtherModules(triaged, incident),
        Domain.IncidentAutoResolved resolved => ToOtherModules(resolved),
        Domain.IncidentEscalated escalated => ToOtherModules(escalated),
        Domain.ResponseActionRequested requested => ToOtherModules(requested),
        _ => throw new ArgumentOutOfRangeException(nameof(raised), raised.GetType().Name, "A domain event without a translation."),
    };

    private static OutgoingMessage ToOtherModules(Domain.IncidentOpened opened)
    {
        var (tenantId, kind, key) = Address(opened.TenantId, opened.Entity);
        var message = new Messages.IncidentOpened(
            tenantId, opened.IncidentId.Value, kind, opened.Entity.Id, opened.FirstAlertId.Value, opened.OpenedAt, opened.WindowEndsAt);
        return OutgoingMessage.ToOtherModules(message, key);
    }

    private static OutgoingMessage ToOtherModules(Domain.AlertJoinedIncident joined, Incident incident)
    {
        var (tenantId, kind, key) = Address(joined.TenantId, incident.Entity);
        var alert = incident.Alerts.Single(held => held.AlertId == joined.AlertId);
        var message = new Messages.AlertJoinedIncident(
            tenantId, joined.IncidentId.Value, kind, incident.Entity.Id,
            alert.AlertId.Value, alert.Title, alert.Severity.ToString().ToLowerInvariant(), alert.OccurredAt);
        return OutgoingMessage.ToOtherModules(message, key);
    }

    private static OutgoingMessage ToOtherModules(Domain.IncidentTriaged triaged, Incident incident)
    {
        var (tenantId, kind, key) = Address(triaged.TenantId, triaged.Entity);
        var verdict = triaged.Verdict;
        var message = new Messages.IncidentTriaged(
            tenantId, triaged.IncidentId.Value, kind, triaged.Entity.Id,
            verdict.Kind.ToString().ToLowerInvariant(), verdict.Confidence, verdict.Reasons, triaged.TriagedAt,
            [.. incident.Trail.Select(lookup => new Messages.Lookup(lookup.Tool, lookup.Input, lookup.Result))],
            ToContract(incident.DecidedBy));
        return OutgoingMessage.ToOtherModules(message, key);
    }

    private static string? ToContract(TriageDecider? decidedBy) => decidedBy switch
    {
        null => null,
        TriageDecider.Agent => TriageDeciders.Agent,
        TriageDecider.Rules => TriageDeciders.Rules,
        _ => throw new ArgumentOutOfRangeException(nameof(decidedBy), decidedBy, "A decider without a name in the contract."),
    };

    private static OutgoingMessage ToOtherModules(Domain.IncidentAutoResolved resolved)
    {
        var (tenantId, kind, key) = Address(resolved.TenantId, resolved.Entity);
        var message = new Messages.IncidentAutoResolved(tenantId, resolved.IncidentId.Value, kind, resolved.Entity.Id, resolved.ResolvedAt);
        return OutgoingMessage.ToOtherModules(message, key);
    }

    private static OutgoingMessage ToOtherModules(Domain.IncidentEscalated escalated)
    {
        var (tenantId, kind, key) = Address(escalated.TenantId, escalated.Entity);
        var message = new Messages.IncidentEscalated(
            tenantId, escalated.IncidentId.Value, kind, escalated.Entity.Id,
            escalated.Verdict.Confidence, escalated.Verdict.Reasons, escalated.EscalatedAt);
        return OutgoingMessage.ToOtherModules(message, key);
    }

    private static OutgoingMessage ToOtherModules(Domain.ResponseActionRequested requested)
    {
        var (tenantId, kind, key) = Address(requested.TenantId, requested.Entity);
        var message = new Messages.RequestResponseAction(
            tenantId, requested.IncidentId.Value, kind, requested.Entity.Id,
            requested.Verdict.Confidence, requested.Verdict.Reasons, requested.RequestedAt);
        return OutgoingMessage.ToOtherModules(message, key);
    }

    private static (Messages.TenantId TenantId, string EntityKind, string PartitionKey) Address(Domain.TenantId tenantId, Entity entity)
    {
        var messageTenantId = new Messages.TenantId(tenantId.Value);
        var kind = entity.Kind == EntityKind.User ? UserKind : DeviceKind;
        return (messageTenantId, kind, EntityPartitionKey.For(messageTenantId, kind, entity.Id));
    }

    // An entity kind or severity this module does not know is a broken contract, not an expected outcome.
    private static EntityKind ToEntityKind(string kind) => kind switch
    {
        UserKind => EntityKind.User,
        DeviceKind => EntityKind.Device,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The contract knows the entity kinds 'user' and 'device'."),
    };

    private static Severity ToSeverity(string severity) => severity switch
    {
        "low" => Severity.Low,
        "medium" => Severity.Medium,
        "high" => Severity.High,
        "critical" => Severity.Critical,
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, "The contract knows the severities low, medium, high and critical."),
    };
}
