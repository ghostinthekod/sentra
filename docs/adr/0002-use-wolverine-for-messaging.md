# 0002. Use Wolverine as the messaging library

- **Status**: Accepted
- **Date**: 2026-12-04
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0003](0003-use-postgresql-with-ef-core.md), [0005](0005-run-approval-as-a-wolverine-saga.md), [whiteboard](https://claude.ai/artifact/6ZJUQRbryvk2ymuEBpgU2u)

## Context

Every module needs the same messaging plumbing: a transactional outbox so a state change and its event commit together, an inbox so a redelivered message is handled once, retries with a dead-letter path, and a saga for the approval workflow. Writing all of it by hand on the raw Kafka client is possible but is most of a messaging framework. The library must be free to use in a portfolio project and actively maintained.

## Decision

We will use Wolverine from the first milestone for message handling, the outbox and inbox, retries, and sagas, with its Kafka transport and PostgreSQL persistence.

## Alternatives

### Raw Kafka client (Confluent.Kafka) with hand-written outbox and inbox

- **For**: teaches the primitives an interviewer may probe: offsets, commits, rebalancing, idempotency.
- **Against**: weeks of plumbing before any domain behaviour; easy to get subtly wrong.

### MassTransit

- **For**: mature and widely used.
- **Against**: its newest major version is commercially licensed and the last open-source version is on a closing support window.

## Consequences

- **Easier**: outbox, inbox, retries and sagas are configuration plus handlers; handlers are plain methods that are simple to unit test.
- **Harder**: Wolverine's conventions hide what the Kafka client does; the developer must study offsets and commits separately. Smaller community than MassTransit.
- **Follow-up**: handlers live in the Application layer and stay thin: load the aggregate, call it, return events. Domain projects never reference Wolverine.

## Assumptions to verify

- Wolverine propagates the OpenTelemetry trace context through Kafka headers: verified, also across the Ingestion API and the Pipeline Worker: see "One trace across two hosts, and export over OTLP" in [0008](0008-export-telemetry-with-opentelemetry.md). The Aspire dashboard view remains open.
- MassTransit's licensing and support dates as stated above come from memory, not a current check.

## Verified

### Durable outbox to Kafka (2026-12-04, WolverineFx 6.67.0)

Evidence: the tests in `spikes/Sentra.Spikes.Wolverine`, run against PostgreSQL 17 and Kafka in containers, with EF Core 10 and the Npgsql provider 10.0.4.

- **Holds.** A row saved through `IDbContextOutbox<TDbContext>` and an event published on it commit in one transaction, in both directions: when the insert fails no event is published, and when the event cannot be stored the row is not saved.
- **Holds.** An event committed while Kafka was unreachable was in Wolverine's outgoing table in PostgreSQL after the process stopped, and the next process relayed it to the topic. Without `UseDurableOutbox()` on the endpoint the same event is lost. Durability is therefore opt-in per sending endpoint; Wolverine also documents a policy that makes every sending endpoint durable, which the spike did not use.
- **Holds.** The Kafka record key is set with `DeliveryOptions.PartitionKey`; the event landed on the named topic with the key `tenant-a:user-1`.
- **Holds.** On the topic the record value is the event as plain JSON, readable by a client that knows nothing of Wolverine. Wolverine's metadata travels in Kafka headers. The `message-type` header is the .NET type's full name, or the name given with `[MessageIdentity]` when the message declares one.

What the spike changes for the build:

- Messages in `Sentra.Contracts` declare a message identity, so the name on the wire does not depend on a .NET namespace and a rename does not break consumers or replay. The identity is declared with Wolverine's `[MessageIdentity]` attribute, so `Sentra.Contracts` references the WolverineFx package for that attribute alone.
- EF Core 11 and its Npgsql provider target .NET 11. On .NET 10 the project stays on the EF Core 10 line.

Observed while writing the spike, with no test behind them:

- WolverineFx 6 no longer contains its runtime code generator. Without the `WolverineFx.RuntimeCompilation` package the host threw at the first message, with an error that names the package and the alternative of generating the code ahead of time.
- With `AutoProvision()` on the Kafka transport and `AddResourceSetupOnStartup()` together, a host did not start while Kafka was unreachable: creating the topics timed out. Which of the two settings is responsible was not separated.

Not covered: the crash was a graceful stop of a process that could not reach Kafka. A process killed between the commit and the relay was not tested; the recovery path is the same table, but another node must first take over the dead node's messages.

### Inbox, retries and dead letters from Kafka (2026-12-04, WolverineFx 6.67.0)

Evidence: `ConsumingTests` in the same spike project. The handler saves a row through EF Core under Wolverine's transactional middleware; the listener uses `UseDurableInbox()`.

- **Holds.** A second record with the same envelope id, consumed by the next host, is handled once.
- **Holds.** A handler that throws is retried by the configured policy (`OnException<T>().RetryWithCooldown(...)`): two failures, then success on the third attempt.
- **Holds.** A message that keeps failing is set aside after the retries, here four attempts in all, and the next message on the topic is handled. It goes to the `wolverine_dead_letters` table in PostgreSQL.
- **Holds.** A dead letter is replayed through `IDeadLetters.ReplayAsync`: it is handled and leaves the table.
- **Holds with a setting.** With `.Sequential()` on the listener, messages for one Kafka key were handled in order. In a control run without it, not kept as a test, they were handled out of order. See ADR 0001.

What the spike changes for the build:

- Every listener whose handler depends on order per key (the Pipeline Worker and the Response Worker) is configured `.UseDurableInbox().Sequential()`, and ticket 10 keeps a test on it. A sequential listener handles one message at a time across all its partitions, so the throughput of a worker no longer grows with the partition count as ADR 0001 expected. Ticket 10 tested two workers and did not lift this limit; Wolverine's processing by key was not tried. It is listed as open in the Incidents design's risks.
- The dead-letter list and replay in the Analyst API (ticket 18) read and replay through Wolverine's `IDeadLetters`, not a Kafka topic.

Observed while writing the spike, with no test behind them:

- The duplicate was also handled once in a control run without `UseDurableInbox()`. Which setting provides the de-duplication was not isolated, so the claim above is only for the configuration tested.
- Replay did not happen within 60 seconds when earlier hosts had used the same database in the default `Balanced` durability mode. The single-host tests therefore run in `DurabilityMode.Solo`. The likely cause is a leftover node record still holding leadership, which matters after an unclean shutdown in production; it was not investigated.
- A second consumer joining a group needs a rebalance before it receives anything. The test waits 15 seconds for it.

Not covered: a real redelivery of an uncommitted offset; a duplicate arriving after Wolverine has cleaned the handled envelope out of its inbox table; the same business message sent again under a new envelope id; a killed process. Both hosts ran in one test process.

### Handlers in the Application layer (2026-12-04, WolverineFx 6.67.0)

Evidence: the integration tests in `tests/Sentra.Tests.Incidents`, which run the Pipeline Worker against PostgreSQL and Kafka in containers.

- **Holds.** Wolverine finds `AlertReceivedHandler` in the Application assembly by naming convention once that assembly is added to discovery. The Application project does not reference Wolverine.
- **Holds with a setting.** The handler takes its ports through its constructor, and the ports are implemented by internal classes in Infrastructure. Wolverine 6 generates handler code that constructs dependencies itself and by default refuses to fall back to the container (`ServiceLocationPolicy.NotAllowed`): the first run failed with `InvalidServiceLocationException`, and every alert went to the error queue. With `ServiceLocationPolicy.AlwaysAllowed` the handler runs. The cost is a container lookup per message instead of generated constructor calls.
- **Holds.** An incident saved and an `IncidentOpened` published through `IDbContextOutbox<TDbContext>` from inside a handler reach the database and the topic, with the Kafka key from `DeliveryOptions.PartitionKey`.
- **Holds.** A message published by one host (the Ingestion API) is handled by another (the Pipeline Worker); `tests/Sentra.Tests.AppHost` posts an alert and finds the incident.

Not covered: whether the durable inbox record and the handler's own commit are one transaction when the handler commits through `IDbContextOutbox`. The module does not rely on it: a second copy of an alert is looked up by its received time, finds the incident that holds it, and changes nothing; a test covers the copy that arrives after a newer incident opened. The handler shape itself is decided in [0010](0010-handlers-commit-through-a-unit-of-work-port.md).

### Retry after a refused concurrent change (2026-12-04, WolverineFx 6.67.0)

Evidence: `A_triage_overtaken_by_a_new_alert_is_handled_again_and_gives_way_to_the_triage_of_both_alerts` in `tests/Sentra.Tests.Incidents`. A triage is held open while a second alert joins the incident, so its commit is refused with `DbUpdateConcurrencyException`.

- **Holds.** With `OnException<DbUpdateConcurrencyException>().RetryTimes(3)` the message is handled again with freshly loaded state, finds itself stale and does nothing; the triage of both alerts gives the one verdict, and no message is dead-lettered.
- **Control.** With the policy removed, the test failed.
