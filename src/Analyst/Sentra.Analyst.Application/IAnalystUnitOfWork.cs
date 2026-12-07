namespace Sentra.Analyst.Application;

public interface IAnalystUnitOfWork
{
    /// <summary>Saves what the handler added together with the record that the message was handled: both happen, or neither.</summary>
    Task CommitAsync(CancellationToken ct);

    /// <summary>
    /// Saves the changed aggregate and hands over the messages in one transaction: both happen, or neither.
    /// Answers false, and saves nothing, when someone else changed the aggregate since it was read.
    /// </summary>
    Task<bool> TryCommitAsync(IReadOnlyCollection<OutgoingMessage> messages, CancellationToken ct);
}
