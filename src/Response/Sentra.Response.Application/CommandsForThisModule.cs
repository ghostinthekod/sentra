using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>The commands this module sends to itself because of what happened to a response action.</summary>
internal static class CommandsForThisModule
{
    // A first value, not a product decision: the pause grows with every failed attempt.
    private static readonly TimeSpan ExecutionRetryPause = TimeSpan.FromSeconds(2);

    public static IEnumerable<OutgoingMessage> ToCommandsForThisModule(this ResponseAction action) =>
        action.DomainEvents.SelectMany(raised => CommandsAfter(raised, action));

    private static IEnumerable<OutgoingMessage> CommandsAfter(IDomainEvent raised, ResponseAction action) => raised switch
    {
        // The timer of a held action: it expires at its approval deadline unless an analyst decides first.
        ResponseActionHeld when action.ApprovalDeadline is { } deadline =>
            [OutgoingMessage.ToThisModuleAfter(new ExpireResponseAction(action.TenantId.Value, action.Id.Value), deadline - action.RequestedAt)],

        // Sent here and not on reading the announcement from the topic: a replay of the topic must not repeat real actions (ADR 0001).
        ResponseActionApproved => [OutgoingMessage.ToThisModule(Execute(action))],

        // Attempts are left: ask the executor again after a pause.
        ExecutionAttemptFailed { AttemptsLeft: > 0 } failed =>
            [OutgoingMessage.ToThisModuleAfter(Execute(action), ExecutionRetryPause * failed.Attempt)],
        _ => [],
    };

    private static ExecuteResponseAction Execute(ResponseAction action) => new(action.TenantId.Value, action.Id.Value);
}
