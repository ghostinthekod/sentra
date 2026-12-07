# 0001. Use Kafka for events between modules

- **Status**: Accepted
- **Date**: 2026-12-04
- **Related**: [0002](0002-use-wolverine-for-messaging.md), [0005](0005-run-approval-as-a-wolverine-saga.md), [whiteboard](https://claude.ai/artifact/6ZJUQRbryvk2ymuEBpgU2u)

## Context

Sentra's modules communicate only through messages. The pipeline needs per-entity ordering (events about one user or device in one tenant must be processed in order), several competing worker replicas, retries, and handling of messages that keep failing. We also want to replay past alerts and incidents: to rebuild read models and to try a new triage rule or prompt against history. The project deploys to Azure, where Event Hubs offers a Kafka-compatible endpoint.

## Decision

We will use Kafka as the broker for all module events, with topics `sentra.alerts`, `sentra.incidents` and `sentra.responses`, keyed by tenant + entity. In Azure the same clients connect to Event Hubs' Kafka endpoint.

## Alternatives

### Azure Service Bus

- **For**: per-message retry and dead-lettering, scheduled delivery and sessions are built in, which fits the approval workflow directly; Azure-native.
- **Against**: consumed messages are gone, so there is no replay; that was the deciding requirement.

### Kafka for ingest, Service Bus for workflow

- **For**: each broker does the job it is built for; closest to a production design at scale.
- **Against**: two brokers to run, learn and test in a 3-5 week project.

## Consequences

- **Easier**: replay by starting a new consumer group from the beginning of a topic; high-volume ingest; existing Kafka knowledge carries over.
- **Harder**: Kafka cannot delay a message, so the approval timeout is scheduled elsewhere (see 0005). A failing message blocks its partition, so it must be moved to a dead-letter store after a few retries. Parallelism per worker is capped by the partition count, chosen up front.
- **Follow-up**: replay is limited to projections and triage dry runs; a live executor must never re-read `sentra.responses` from the start. Consumers stay idempotent through an inbox.

## Assumptions to verify

- Event Hubs' Kafka endpoint is available on the tier we deploy to. Check the Event Hubs tier comparison before the Azure milestone.
- 12 partitions per topic is enough headroom. Revisit if a load test shows consumer lag with all replicas busy.

## Verified

### Consumer group and order per key (2026-12-04, WolverineFx 6.67.0, Kafka in a container)

Evidence: `ConsumingTests` in `spikes/Sentra.Spikes.Wolverine`: two hosts in one consumer group on a topic with 4 partitions, 120 messages over 6 keys.

- **Holds.** Each message was handled once, both hosts handled some, and all messages of one key went to one host.
- **Holds only with a setting.** Order per key was kept when the Wolverine listener was `.Sequential()`. In a control run without it, not kept as a test, the handlers ran out of order with the durable inbox. Whether the records were also out of order on the topic was not checked. Details in [0002](0002-use-wolverine-for-messaging.md).

Not covered: a consumer leaving or joining while messages are in flight. That is ticket 10.

### Two Pipeline Workers (2026-12-04, WolverineFx 6.67.0, Kafka in a container)

Evidence: `ReplicaTests` in `tests/Sentra.Tests.Incidents`: two Pipeline Worker hosts in one process, one consumer group, the alerts topic with 12 partitions, 72 alerts over 12 entities.

- **Holds.** Both workers were members of the group with partitions each before the alerts were published.
- **Holds.** Every entity ended with one incident, opened by its first alert and holding all its alerts. An alert applied before an earlier one would have opened a second incident.
- **Holds.** With one worker stopped while the second half of the alerts was being published, the result was the same: no alert lost, none in two incidents.
- **Control.** With only `.Sequential()` removed from the worker, the two tests above failed (alerts were missing from their incidents, or an entity had more than one) and the other replica tests passed. With it, they pass.

Not covered: a worker that is killed instead of stopped; workers in separate processes; throughput. The listener is sequential, so one worker handles one alert at a time across all its partitions. Wolverine's processing by key, which ADR 0002 named as the way to lift that, was not tried.
