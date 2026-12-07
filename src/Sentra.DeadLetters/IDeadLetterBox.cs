namespace Sentra.DeadLetters;

/// <summary>A message this host gave up on after its retries and set aside, with why.</summary>
public sealed record DeadLetter(Guid Id, string MessageType, string ExceptionType, string Reason, DateTimeOffset SentAt);

/// <summary>The messages this host set aside, for a person to look at and to replay once the cause is fixed.</summary>
public interface IDeadLetterBox
{
    /// <summary>The dead letters that wait for a decision, newest first. One that is being replayed is no longer among them.</summary>
    Task<IReadOnlyList<DeadLetter>> WaitingAsync(CancellationToken ct);

    /// <summary>
    /// Hands the dead letter back to be handled again; that happens shortly after, not within this call.
    /// False when there is no such dead letter.
    /// </summary>
    Task<bool> TryReplayAsync(Guid id, CancellationToken ct);
}
