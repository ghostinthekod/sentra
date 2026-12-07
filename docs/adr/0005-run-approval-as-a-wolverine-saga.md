# 0005. Run response-action approval as a Wolverine saga with a timeout stored in PostgreSQL

- **Status**: Superseded by [0015](0015-run-approval-as-handlers-on-the-response-action.md)
- **Date**: 2026-12-04
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0002](0002-use-wolverine-for-messaging.md), [whiteboard](https://claude.ai/artifact/6ZJUQRbryvk2ymuEBpgU2u)

## Context

A response action goes through a lifecycle: requested, checked against the tenant's guardrail policy, then approved, blocked, or held for a human. A held action waits for an analyst's decision but must expire if none arrives in time. The decision and the timeout can race. An approved action must be executed once in effect, even when messages are redelivered. Kafka has no delayed delivery (see 0001).

## Decision

We will model the lifecycle as a Wolverine saga in the Response module, with the approval timeout as a scheduled message that Wolverine persists in PostgreSQL and delivers when due.

## Alternatives

### Hand-rolled state table with a polling timeout

- **For**: nothing hidden; shows the state machine and the timeout race explicitly.
- **Against**: re-implements correlation, persistence and scheduling that Wolverine already provides.

### Azure Durable Functions

- **For**: durable timers and human-interaction patterns are first-class; reads as straight-line code.
- **Against**: a second hosting and programming model next to the worker hosts; ties the workflow to Azure Functions.

## Consequences

- **Easier**: the lifecycle is one class with a handler per message; timeouts survive restarts.
- **Harder**: the saga is an orchestration object, and domain rules can drift into it.
- **Follow-up**:
  - The saga coordinates; the `ResponseAction` aggregate owns the rules and the state transitions.
  - Whichever of decision and timeout arrives first settles the action; the later one is ignored.
  - The executor is idempotent, keyed by the action's identifier.
  - Each transition is written to the immutable audit log.

## Assumptions to verify

- None open. The saga itself (state, concurrency between the decision and the timeout) is first exercised in tickets 20 and 21.

## Verified

### Scheduled message across a restart (2026-12-04, WolverineFx 6.67.0)

Evidence: `ConsumingTests` in `spikes/Sentra.Spikes.Wolverine`, with the PostgreSQL message store.

- **Holds only with a setting.** A message scheduled 20 seconds ahead with `IMessageBus.ScheduleAsync`, in a host that then stopped, was delivered once by the next host, no earlier than it was due, when the hosts were configured with `opts.Policies.UseDurableLocalQueues()`.
- **Fails by default.** Without that setting the scheduled message was not delivered by the next host; a test keeps this. In a control run that is not kept as a test, the message was absent from Wolverine's incoming table after the first host stopped, and `Durability.AlwaysMakeScheduledMessagesDurable = true` alone did not change the outcome.

What the spike changes for the build: the Response Worker enables durable local queues, and ticket 21 keeps a test that an approval timeout survives a restart.

Not covered: the message was scheduled outside a handler and outside a saga. A timeout returned from a saga, and a process killed instead of stopped, were not tested. Both hosts ran in one test process.

### Scheduled message across a restart of the Pipeline Worker (2026-12-04)

Evidence: `A_triage_scheduled_before_the_worker_stops_runs_after_a_new_worker_starts` in `tests/Sentra.Tests.Incidents`. A worker schedules a `TriageDue` 20 seconds ahead and is stopped; a new worker started afterwards gives the incident its verdict. In a control run with only `UseDurableLocalQueues()` removed, this test failed (no verdict after a minute) and the other replica tests passed. The stop is graceful; a killed process was not tested.
