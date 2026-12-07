# 0013. A host lists and replays its own dead letters

- **Status**: Accepted
- **Date**: 2026-12-05
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0002](0002-use-wolverine-for-messaging.md), [0003](0003-use-postgresql-with-ef-core.md), [0007](0007-isolate-tenants-in-a-shared-database.md), [Analyst design](../design/analyst.html)

## Context

A message that keeps failing must not block its Kafka partition (ADR 0001). Wolverine sets it aside in the `wolverine_dead_letters` table of the host's own message store and can replay it (ADR 0002, spike). A person needs to see such messages with the reason and replay them once the cause is fixed; the Analyst API is the only host people reach.

Each host keeps Wolverine's tables in a schema of its own (`wolverine_incidents`, `wolverine_analyst`), so that no host recovers another's messages (ADR 0003). Wolverine's dead-letter interface (`IMessageStore.DeadLetters`) works on the store of the host it runs in. WolverineFx 6.67.0 can add a second store to a host, but in a role whose recovery behaviour towards another host's inbox and outbox was not examined.

A dead letter may be a message that cannot be read at all, so the tenant it names cannot be trusted. `CLAUDE.md` asks every query to carry a `TenantId`.

## Decision

We will let a host list and replay only the dead letters of its own message store, through Wolverine's dead-letter interface behind the port `IDeadLetterBox`. The Analyst API does this for its own listener at `/dead-letters`, as a view for whoever operates Sentra, not scoped to a tenant.

## Alternatives

### The Analyst API reads and updates the dead-letter tables of the other hosts with SQL

- **For**: one screen shows the Pipeline Worker's dead letters too, which is where most of them will be; little code.
- **Against**: it depends on the layout of Wolverine's tables, which a version upgrade may change, and it reaches into another host's store against ADR 0003. Replay would mean setting Wolverine's `replayable` flag by hand.

### The Analyst API registers the other hosts' stores as additional Wolverine stores

- **For**: Wolverine's own interface for every store.
- **Against**: not examined whether the Analyst API would then also recover the other host's inbox and outbox, which ADR 0003 rules out.

### Hosts announce their dead letters and take replay requests as messages

- **For**: keeps "modules talk only through messages"; the Analyst API holds a read model of all dead letters.
- **Against**: Wolverine gives no hook that was found for "a message was dead-lettered"; a host would poll its own table. Much machinery before the first dead letter of the pipeline has been seen.

### Dead letters per tenant

- **For**: the rule that every query carries a `TenantId` holds without exception.
- **Against**: the tenant would be read out of a message that failed, possibly because it is malformed. Replay is an operator's act on the pipeline, not an analyst's act for a customer.

## Consequences

- **Easier**: no host touches another's message store; listing and replay use the interface the spike already proved.
- **Harder**: the dead letters of the Pipeline Worker, and later of the Response and Projection Workers, are not visible in the Analyst API. Until that is decided they are read in the worker's own schema with SQL.
- **Follow-up**:
  - The Analyst listener sets a message that breaks the contract (`ArgumentException`) aside at once, retries any other failure three times with pauses and then sets the message aside; the tests count one and four attempts.
  - A replayed message is handled like any other, so it must be safe to handle twice: the escalation handler opens nothing when the incident has an escalation.
  - `/dead-letters` is the one query without a tenant, and the reason it shows is an exception's message, which can carry a tenant's data. When analysts sign in (ticket 28) it must be open to an operator role only.
  - How the other hosts' dead letters reach a person is open and needs its own decision.

## Assumptions to verify

- Replay works with the durability mode the hosts run in (`Balanced`). The spike saw replay stall when earlier hosts had left node records in the same database, and ran in `Solo`. The Analyst API's tests run `Balanced` against a fresh database and replay within seconds; a restart after an unclean stop was not tested.
