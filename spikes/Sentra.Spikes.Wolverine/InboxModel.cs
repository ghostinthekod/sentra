using System.Collections.Concurrent;
using System.Diagnostics;

namespace Sentra.Spikes.Wolverine;

public sealed record InboxMessage(Guid Id, string Key, int Sequence, string Behaviour);

public sealed record ScheduledPing(Guid Id);

/// <summary>Names the host a handler ran in, so a test can tell two consumers apart.</summary>
public sealed record NodeName(string Value);

public sealed class HandledRow
{
    public long Position { get; init; }

    public Guid MessageId { get; init; }

    public required string Node { get; init; }

    public required string Key { get; init; }

    public int Sequence { get; init; }
}

public static class InboxMessageHandler
{
    public const string FailTwice = "fail-twice";
    public const string Poison = "poison";

    public static ConcurrentDictionary<Guid, int> Attempts { get; } = new();

    public static ConcurrentDictionary<Guid, string> TraceIds { get; } = new();

    public static bool PoisonIsCured { get; set; }

    // Wolverine's transactional middleware saves the row and marks the message as handled in one transaction.
    public static void Handle(InboxMessage message, SpikeDbContext db, NodeName node)
    {
        var attempt = Attempts.AddOrUpdate(message.Id, 1, (_, attempts) => attempts + 1);
        TraceIds[message.Id] = Activity.Current?.TraceId.ToString() ?? "none";
        FailWhenToldTo(message, attempt);

        db.Handled.Add(new HandledRow { MessageId = message.Id, Node = node.Value, Key = message.Key, Sequence = message.Sequence });
    }

    private static void FailWhenToldTo(InboxMessage message, int attempt)
    {
        if (message.Behaviour == FailTwice && attempt <= 2)
        {
            throw new InvalidOperationException($"Attempt {attempt} fails on purpose.");
        }

        if (message.Behaviour == Poison && !PoisonIsCured)
        {
            throw new InvalidOperationException("Poison message.");
        }
    }
}

public static class ScheduledPingHandler
{
    public static void Handle(ScheduledPing ping, SpikeDbContext db, NodeName node)
    {
        db.Handled.Add(new HandledRow { MessageId = ping.Id, Node = node.Value, Key = "scheduled", Sequence = 0 });
    }
}
