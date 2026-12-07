using System.Collections.Concurrent;
using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

/// <summary>Every message about a closed escalation that reached the topic, duplicates included.</summary>
public sealed class ClosedEscalations
{
    private readonly ConcurrentQueue<EscalationClosed> _closed = new();

    public void Add(EscalationClosed closed) => _closed.Enqueue(closed);

    public IReadOnlyList<EscalationClosed> Of(Guid escalationId) => [.. _closed.Where(closed => closed.EscalationId == escalationId)];
}

public sealed class EscalationClosedHandler(ClosedEscalations closed)
{
    public void Handle(EscalationClosed message) => closed.Add(message);
}
