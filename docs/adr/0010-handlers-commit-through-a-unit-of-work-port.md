# 0010. Handlers commit through a unit-of-work port

- **Status**: Superseded by [0021](0021-commit-on-the-handlers-own-message-context.md)
- **Date**: 2026-12-04
- **Related**: amends the follow-up of [0002](0002-use-wolverine-for-messaging.md) ("load the aggregate, call it, return events"); [Incidents design](../design/incidents.html)

## Context

ADR 0002 expected a handler to return its events and let Wolverine's transactional middleware save and publish them. Two facts found while building the Incidents module stand against that shape. A message to Kafka needs a partition key (tenant + entity, ADR 0001), and with Wolverine the key is set through `DeliveryOptions`, a Wolverine type. The Application layer may not reference Wolverine. The transactional middleware was verified only for a handler that takes the `DbContext` itself (spike, ADR 0002), which an Application handler may not do either.

## Decision

We will have Application handlers commit through a port, `IIncidentsUnitOfWork.CommitAsync(messages, ct)`, where each message carries its partition key. Infrastructure implements it on Wolverine's `IDbContextOutbox<TDbContext>`, which stores the aggregate and the messages in one transaction.

## Alternatives

### Return events and use Wolverine's transactional middleware

- **For**: the thinnest handler; what ADR 0002 intended.
- **Against**: the partition key would need a Wolverine type in the Application layer, or a rule on the sending endpoint that was not found. Whether the middleware wraps a handler that reaches the `DbContext` only through ports is not verified.

### Put the Wolverine handler in Infrastructure and call an Application use case from it

- **For**: Wolverine types stay in Infrastructure; the use case is plain.
- **Against**: two classes per message for no added behaviour.

### Make the port implementations public

- **For**: Wolverine could construct them in generated code, and the host would not need service location.
- **Against**: Infrastructure classes become part of the module's public surface. Does not solve the partition key.

## Consequences

- **Easier**: the handler states its transaction boundary in one line; Application stays free of Wolverine.
- **Harder**: the host runs with `ServiceLocationPolicy.AlwaysAllowed`, because the ports are implemented by internal classes: one container lookup per message, and Wolverine no longer objects to service location anywhere in that host.
- **Harder**: the port gives up marking the incoming message handled in the same transaction. The port's `IDbContextOutbox` comes from the container, not from the handler's own message context, so its commit knows nothing of the message being handled.
- **Verified, 2026-12-06**: with this port, the durable inbox marks a message handled after the handler's commit, in a separate step, not in the same transaction. Right after `CommitAsync` the message's inbox record still says `Incoming`; it changes only once the handler has returned (`InboxTests` in Sentra.Tests.Incidents, which fails should the port's commit start marking the inbox too). A crash between the two hands the message to its handler again, so every handler must give the same result when it handles a message twice.
- **Assumed, not verified**: the gap comes from the port's design, not from Wolverine. Wolverine's transactional middleware marks the message handled inside the handler's transaction (`MarkIncomingEnvelopeAsHandledInTransactionAsync`). A port built on the handler's own message context might do the same; a spike would check it with `InboxTests`. Handlers must cope with a message twice either way, because delivery from Kafka is at least once.
- **Corrected, 2026-12-07**: with the user's agreement, the inbox finding above was reworded to put the gap on the port, not on Wolverine, and the cost of giving up same-transaction marking was added.
- **Follow-up**: the Response module uses the same port shape; if a second module copies `OutgoingMessage`, it moves to a shared place.
