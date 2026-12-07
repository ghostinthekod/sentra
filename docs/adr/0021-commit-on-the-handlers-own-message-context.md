# 0021. Commit on the handler's own message context

- **Status**: Accepted
- **Date**: 2026-12-07
- **Related**: supersedes [0010](0010-handlers-commit-through-a-unit-of-work-port.md); [0002](0002-use-wolverine-for-messaging.md), [0003](0003-use-postgresql-with-ef-core.md), [0012](0012-endpoints-call-use-cases-and-answer-a-conflict.md), [0014](0014-keep-shared-looking-types-as-a-copy-per-module.md), [0015](0015-run-approval-as-handlers-on-the-response-action.md)

## Context

ADR 0010 has Application handlers commit through a unit-of-work port, implemented on Wolverine's `IDbContextOutbox<TDbContext>`. That outbox is a message context of its own, taken from the container, so its commit knows nothing of the message being handled. `InboxTests` showed that the durable inbox therefore marks the message handled after the commit, in a separate step: a crash between the two leaves the change stored and the message still `Incoming`, to be handled again.

Wolverine's own transactional middleware does both in one transaction. Its `EfCoreEnvelopeTransaction`, enlisted in the handler's message context, calls `MarkIncomingEnvelopeAsHandledInTransactionAsync` inside the handler's database transaction before committing, and sets the envelope's status to `Handled` only after the commit succeeds. The durable receiver then skips its own mark. Outgoing messages are flushed only by that commit. (WolverineFx 6.67.0, source read at tag `V6.67.0`.) With service location, Wolverine resolves `IMessageContext` in the handler's scope to the context of the message being handled (`ScopedMessageContextHolder`).

## Decision

We will keep the unit-of-work ports of ADR 0010, and implement each on the handler's own `IMessageContext`: the commit enlists an `EfCoreEnvelopeTransaction` for the module's `DbContext` in that context, begins a database transaction, publishes the messages through the context, saves, and commits, so the aggregate, its messages and the mark that the incoming message was handled are stored in one transaction.

## Alternatives

### Keep the port on `IDbContextOutbox` (ADR 0010 as it was)

- **For**: only public Wolverine API; no cast.
- **Against**: the inbox is marked outside the transaction, so a crash between the two redelivers a message whose change is already stored.

### Return events and use Wolverine's transactional middleware

- **For**: Wolverine marks the inbox in the transaction with no code of ours.
- **Against**: the reasons of ADR 0010 still hold: the partition key needs a Wolverine type in the Application layer.

### Put the Wolverine handler in Infrastructure and call an Application use case from it

- **For**: the handler could take Wolverine's `MessageContext` as a parameter instead of resolving it.
- **Against**: two classes per message for no added behaviour, as in ADR 0010.

### One shared commit helper instead of a copy per module

- **For**: the commit is behaviour that must stay the same in every module, and it leans on a type from Wolverine's `Internals` namespace; a change after a Wolverine upgrade would be made once.
- **Against**: it needs a new project shared by the Infrastructure of three modules, which nothing shares today (ADR 0014 keeps even shared-looking types per module). The commit is about fifteen lines, and each copy is guarded by its module's `InboxTests`, which fail the moment one copy stops marking in the transaction. Chosen against for now; ADR 0014's trigger for looking again is met, so a fourth module or a Wolverine upgrade that changes the commit reopens it.

## Consequences

- **Easier**: a handled message and the change it caused are stored together, or neither is. The Analyst port's documented promise ("together with the record that the message was handled: both happen, or neither") now holds.
- **Harder**: the ports use `EfCoreEnvelopeTransaction` from Wolverine's `Internals` namespace and cast `IMessageContext` to `MessageContext`, failing with a message naming this ADR if the cast does not hold. Both types are public, but a Wolverine upgrade may change them. `InboxTests` in Sentra.Tests.Incidents, Sentra.Tests.Analyst and Sentra.Tests.Response fail if the mark leaves the transaction: each compares the transaction that last wrote the inbox row (Postgres' `xmin`) with the one that stored the module's row.
- **Harder**: the same commit is copied in three modules (see the last alternative).
- **A failed commit leaves nothing behind**: the database transaction is disposed where it began, so a save that throws is rolled back, and messages are sent only by the commit, so the failed attempt's messages are never sent. The Incidents and Response handlers retry on `DbUpdateConcurrencyException` in a new scope that enlists a new transaction in the same context; their race tests pass (`ReplicaTests`, `ExecutionTests`, `ExpiryTests`). The Analyst endpoints answer a conflict without retrying.
- **Unchanged**: handlers still give the same result when they handle a message twice. Kafka delivers at least once, and a message can be redelivered before it reaches the inbox.
- **Affects accepted ADRs**: ADR 0012's verified line ("a save through `IDbContextOutbox` outside a message handler stores the escalation and the message together, and a save refused for its version publishes nothing") and ADR 0015's assumption about a delayed message sent through `IDbContextOutbox` now rest on this commit instead; the tests they name still run against it.

## Assumptions to verify

- Outside message handling (an Analyst endpoint calling a use case), `IMessageContext` resolves to a fresh context without an envelope, and the commit then marks nothing and sends the messages after it. Covered by the Analyst endpoint tests that claim, close and decide; not checked against Wolverine's source.
- That nothing of a failed attempt is sent on Wolverine's inline retry rests on the race tests above, not on Wolverine's source: whether Wolverine clears the context's outstanding messages between attempts was not read.
