using Microsoft.EntityFrameworkCore;
using Sentra.Response.Application;
using Wolverine;
using Wolverine.Runtime;
using EfCoreEnvelopeTransaction = Wolverine.EntityFrameworkCore.Internals.EfCoreEnvelopeTransaction;

namespace Sentra.Response.Infrastructure.Persistence;

/// <summary>
/// Commits on the context of the message being handled, so the response action, its messages and the mark that the
/// message was handled are stored in one transaction (ADR 0021).
/// </summary>
internal sealed class ResponseUnitOfWork(ResponseDbContext db, IMessageContext context) : IResponseUnitOfWork
{
    // Wolverine resolves the handler's own context here, which is the one whose envelope the commit can mark.
    private MessageContext Handling => context as MessageContext
        ?? throw new InvalidOperationException("IMessageContext did not resolve to Wolverine's MessageContext; see ADR 0021.");

    public async Task CommitAsync(IReadOnlyCollection<OutgoingMessage> messages, CancellationToken ct)
    {
        var handling = Handling;
        var transaction = new EfCoreEnvelopeTransaction(db, handling);
        await handling.EnlistInOutboxAsync(transaction);

        // Rolled back here if the save fails; messages are sent only by the commit, so a failed one sends nothing.
        // The whole transaction is the unit that fails, so the save needs no savepoint of its own.
        db.Database.AutoSavepointsEnabled = false;
        await using var dbTransaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var outgoing in messages)
        {
            await handling.PublishAsync(
                outgoing.Message,
                new DeliveryOptions { PartitionKey = outgoing.PartitionKey, ScheduleDelay = outgoing.Delay });
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
