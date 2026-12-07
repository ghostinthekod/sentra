namespace Sentra.Response.Application;

public interface IResponseUnitOfWork
{
    /// <summary>Saves the response action and hands over the messages in one transaction: both happen, or neither.</summary>
    Task CommitAsync(IReadOnlyCollection<OutgoingMessage> messages, CancellationToken ct);
}

/// <summary>
/// A message this module sends: to other modules, with the key that keeps messages about one entity in order,
/// or to itself, at once or after a delay.
/// </summary>
public sealed record OutgoingMessage
{
    private OutgoingMessage(object message, string? partitionKey, TimeSpan? delay)
    {
        Message = message;
        PartitionKey = partitionKey;
        Delay = delay;
    }

    public object Message { get; }

    public string? PartitionKey { get; }

    public TimeSpan? Delay { get; }

    public static OutgoingMessage ToOtherModules(object message, string partitionKey) => new(message, partitionKey, null);

    public static OutgoingMessage ToThisModule(object message) => new(message, null, null);

    public static OutgoingMessage ToThisModuleAfter(object message, TimeSpan delay) => new(message, null, delay);
}
