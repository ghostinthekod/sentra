using Wolverine.Persistence.Durability;
using Wolverine.Persistence.Durability.DeadLetterManagement;

namespace Sentra.DeadLetters;

/// <summary>Reads and replays through Wolverine's own dead-letter store of this host (ADR 0013).</summary>
internal sealed class WolverineDeadLetterBox(IMessageStore store) : IDeadLetterBox
{
    public async Task<IReadOnlyList<DeadLetter>> WaitingAsync(CancellationToken ct)
    {
        // Wolverine gives the oldest page first and a hundred at a time. The list has no paging yet, so it asks
        // for everything: a cut list would hide the newest dead letters, the ones just set aside.
        var waiting = await store.DeadLetters.QueryAsync(new DeadLetterEnvelopeQuery { Replayable = false, PageSize = int.MaxValue }, ct);
        return [.. waiting.Envelopes
            .OrderByDescending(letter => letter.SentAt)
            .Select(letter => new DeadLetter(letter.Id, letter.MessageType, letter.ExceptionType, letter.ExceptionMessage, letter.SentAt))];
    }

    public async Task<bool> TryReplayAsync(Guid id, CancellationToken ct)
    {
        // One statement finds and marks the dead letter, so the answer is true to what happened.
        var replayed = await store.DeadLetters.ReplayMatchingAsync(new DeadLetterEnvelopeQuery([id]), ct);
        return replayed.Affected > 0;
    }
}
