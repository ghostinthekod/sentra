using Sentra.Analyst.Domain;
using Sentra.Contracts;
using Domain = Sentra.Analyst.Domain;
using Messages = Sentra.Contracts;

namespace Sentra.Analyst.Application;

/// <summary>The one place where this module's domain types and the messages between modules meet (ADR 0009).</summary>
internal static class ContractTranslation
{
    private const string UserKind = "user";
    private const string DeviceKind = "device";

    public static Domain.TenantId ToDomainTenantId(this IncidentEscalated escalated) => new(escalated.TenantId.Value);

    public static IncidentId ToIncidentId(this IncidentEscalated escalated) => new(escalated.IncidentId);

    public static Escalation ToEscalation(this IncidentEscalated escalated) =>
        Escalation.Open(
            EscalationId.New(), escalated.ToDomainTenantId(), escalated.ToIncidentId(),
            new Entity(ToEntityKind(escalated.EntityKind), escalated.EntityId),
            escalated.Confidence, escalated.Reasons, escalated.EscalatedAt);

    /// <summary>The incident as this fact tells it: newly opened, about the entity the fact names.</summary>
    public static Incident ToIncident(this IncidentOpened opened) =>
        Incident.Open(
            new IncidentId(opened.IncidentId), new Domain.TenantId(opened.TenantId.Value),
            new Entity(ToEntityKind(opened.EntityKind), opened.EntityId), opened.OpenedAt);

    public static Incident ToIncident(this IncidentTriaged triaged) =>
        Incident.Open(
            new IncidentId(triaged.IncidentId), new Domain.TenantId(triaged.TenantId.Value),
            new Entity(ToEntityKind(triaged.EntityKind), triaged.EntityId), triaged.TriagedAt);

    public static Incident ToIncident(this IncidentAutoResolved resolved) =>
        Incident.Open(
            new IncidentId(resolved.IncidentId), new Domain.TenantId(resolved.TenantId.Value),
            new Entity(ToEntityKind(resolved.EntityKind), resolved.EntityId), resolved.ResolvedAt);

    /// <summary>The incident as this fact tells it: about the entity the fact names, and known since the alert occurred.</summary>
    public static Incident ToIncident(this AlertJoinedIncident joined) =>
        Incident.Open(
            new IncidentId(joined.IncidentId), new Domain.TenantId(joined.TenantId.Value),
            new Entity(ToEntityKind(joined.EntityKind), joined.EntityId), joined.OccurredAt);

    public static IncidentAlert ToIncidentAlert(this AlertJoinedIncident joined) =>
        new(joined.AlertId, joined.Title, joined.Severity, joined.OccurredAt);

    // A message written before ADR 0020 carries no trail and does not say who decided.
    public static Triage ToTriage(this IncidentTriaged triaged) =>
        new(
            triaged.ToVerdict(), triaged.Confidence, triaged.Reasons,
            [.. (triaged.Trail ?? []).Select(lookup => new Domain.Lookup(lookup.Tool, lookup.Input, lookup.Result))],
            ToDecider(triaged.DecidedBy), triaged.TriagedAt);

    private static TriageDecider? ToDecider(string? decidedBy) => decidedBy switch
    {
        null => null,
        TriageDeciders.Agent => TriageDecider.Agent,
        TriageDeciders.Rules => TriageDecider.Rules,
        _ => throw new ArgumentOutOfRangeException(nameof(decidedBy), decidedBy, "A decider the contract does not name."),
    };

    // A verdict this module does not know is a broken contract, not an expected outcome.
    private static Verdict ToVerdict(this IncidentTriaged triaged) => triaged.Verdict switch
    {
        "benign" => Verdict.Benign,
        "suspicious" => Verdict.Suspicious,
        "malicious" => Verdict.Malicious,
        _ => throw new ArgumentOutOfRangeException(nameof(triaged), triaged.Verdict, "The contract knows the verdicts 'benign', 'suspicious' and 'malicious'."),
    };

    public static Domain.TenantId ToDomainTenantId(this ResponseActionHeld held) => new(held.TenantId.Value);

    public static ResponseActionId ToActionId(this ResponseActionHeld held) => new(held.ActionId);

    public static HeldResponseAction ToHeldResponseAction(this ResponseActionHeld held) =>
        HeldResponseAction.Hold(
            held.ToActionId(), held.ToDomainTenantId(), new IncidentId(held.IncidentId), ToActionKind(held.Action),
            new Entity(ToEntityKind(held.EntityKind), held.EntityId), held.Reason, held.DecidedAt, held.ApprovalDeadline);

    public static Domain.TenantId ToDomainTenantId(this ResponseActionExpired expired) => new(expired.TenantId.Value);

    public static ResponseActionId ToActionId(this ResponseActionExpired expired) => new(expired.ActionId);

    /// <summary>The messages to other modules that the escalation's events stand for.</summary>
    public static IEnumerable<OutgoingMessage> ToMessagesForOtherModules(this Escalation escalation) =>
        escalation.DomainEvents.Select(ToMessageForOtherModules);

    /// <summary>The messages to other modules that the held action's events stand for.</summary>
    public static IEnumerable<OutgoingMessage> ToMessagesForOtherModules(this HeldResponseAction held) =>
        held.DomainEvents.Select(ToMessageForOtherModules);

    private static OutgoingMessage ToMessageForOtherModules(IDomainEvent raised) => raised switch
    {
        Domain.EscalationClosed closed => ToOtherModules(closed),
        Domain.ApprovalDecided decided => ToOtherModules(decided),
        _ => throw new ArgumentOutOfRangeException(nameof(raised), raised.GetType().Name, "A domain event without a translation."),
    };

    private static OutgoingMessage ToOtherModules(Domain.EscalationClosed closed)
    {
        var tenantId = new Messages.TenantId(closed.TenantId.Value);
        var kind = ToContract(closed.Entity.Kind);
        var message = new Messages.EscalationClosed(
            tenantId, closed.EscalationId.Value, closed.IncidentId.Value, kind, closed.Entity.Id,
            ToContract(closed.Outcome), closed.ClosedBy.Value, closed.ClosedAt);
        return new OutgoingMessage(message, EntityPartitionKey.For(tenantId, kind, closed.Entity.Id));
    }

    private static OutgoingMessage ToOtherModules(Domain.ApprovalDecided decided)
    {
        var tenantId = new Messages.TenantId(decided.TenantId.Value);
        var message = new Messages.ApprovalDecided(
            tenantId, decided.ActionId.Value, ToContract(decided.Decision), decided.DecidedBy.Value, decided.DecidedAt);

        // The key of the action's target: the decision follows the announcement that the action is held, on one partition.
        return new OutgoingMessage(message, EntityPartitionKey.For(tenantId, ToContract(decided.Target.Kind), decided.Target.Id));
    }

    private static string ToContract(ApprovalDecision decision) => decision switch
    {
        ApprovalDecision.Approved => ApprovalDecisions.Approved,
        ApprovalDecision.Rejected => ApprovalDecisions.Rejected,
        _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "A decision without a name in the contract."),
    };

    private static string ToContract(EntityKind kind) => kind switch
    {
        EntityKind.User => UserKind,
        EntityKind.Device => DeviceKind,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "An entity kind without a name in the contract."),
    };

    private static string ToContract(EscalationOutcome outcome) => outcome switch
    {
        EscalationOutcome.TruePositive => EscalationOutcomes.TruePositive,
        EscalationOutcome.FalsePositive => EscalationOutcomes.FalsePositive,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "An outcome without a name in the contract."),
    };

    // A response action this module does not know is a broken contract, not an expected outcome.
    private static ResponseActionKind ToActionKind(string action) => action switch
    {
        ResponseActions.IsolateDevice => ResponseActionKind.IsolateDevice,
        ResponseActions.DisableUser => ResponseActionKind.DisableUser,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "The contract knows the response actions 'isolate-device' and 'disable-user'."),
    };

    // An entity kind this module does not know is a broken contract, not an expected outcome.
    private static EntityKind ToEntityKind(string kind) => kind switch
    {
        UserKind => EntityKind.User,
        DeviceKind => EntityKind.Device,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The contract knows the entity kinds 'user' and 'device'."),
    };
}
