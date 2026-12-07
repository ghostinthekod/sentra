# 0015. Run response-action approval as message handlers on the `ResponseAction` aggregate

- **Status**: Accepted
- **Date**: 2026-12-06
- **Related**: supersedes [0005](0005-run-approval-as-a-wolverine-saga.md); [0002](0002-use-wolverine-for-messaging.md), [0010](0010-handlers-commit-through-a-unit-of-work-port.md); [Response design](../design/response.html)

## Context

0005 planned the life of a response action as a Wolverine saga, with the approval timeout as a scheduled message stored in PostgreSQL. It was written before the Response module existed. Since then:

- The `ResponseAction` aggregate stores its own status (`AwaitingApproval`) in the `response` schema, and is created with the guardrail policy's decision in one step (ticket 19).
- Handlers reach the database only through ports and commit through a unit-of-work port (0010). The Incidents module delays a message to itself that way (`TriageDue`), and a test shows it survives a restart of the worker when durable local queues are on.
- A message about a held action can carry the action's id, so the handler can load the aggregate by it.
- 0005 itself requires that the saga only coordinates and that the aggregate owns the rules and the transitions.

A class that Wolverine treats as a saga must inherit from Wolverine's `Saga` type, and Wolverine stores it as a row of its own, found by the saga id on each message. The Domain project references nothing outside the base class library, and an architecture test enforces that.

What the approval still needs: remember where each action is, find the action a message belongs to, a timeout that survives a restart, and one winner when the decision and the timeout race.

## Decision

We will run the approval as one message handler per transition, each loading the `ResponseAction` by the id on the message, asking it to change state, and committing through the unit-of-work port. The approval timeout stays a delayed message that Wolverine stores in PostgreSQL, as 0005 decided, sent through the same port.

## Alternatives

### Wolverine's `Saga` class, as 0005 decided

- **For**: the framework finds and stores the state per action; the lifecycle reads as one class; it shows a Wolverine feature.
- **Against**: the class inherits from a Wolverine type, so it cannot be the aggregate and must live in Infrastructure, where it can only forward to the aggregate. It keeps a second row per action that repeats the aggregate's status, and the two can disagree. The spike for 0005 never ran a saga that reaches the database only through ports.

### Make `ResponseAction` itself the saga

- **For**: one row, one class.
- **Against**: the Domain project would reference Wolverine, against the dependency rule and its architecture test.

## Consequences

- **Easier**: the Response module looks like Incidents and Analyst: handler, aggregate, repository, unit of work. The status has one home. The approval is still a saga in the pattern sense, a long-running process moved on by messages and a timeout.
- **Harder**: nothing shows the whole lifecycle in one class; the design page carries that picture. The module uses no Wolverine saga, so that feature is not exercised in this project.
- **Follow-up**:
  - Every message about an existing action carries its `ActionId` and its tenant.
  - The aggregate refuses a transition from a state that is not `AwaitingApproval` and says so as a return value. The handler then changes nothing: whichever of decision and timeout arrives first settles the action, the later one is ignored.
  - When the timeout arrives (ticket 21) the decision and the timeout can be handled at the same moment, on the Kafka listener and on a local queue. The action then gets a version column, and the store refuses the second save.
  - The Response Worker turns on durable local queues when it first delays a message (ticket 21), as verified in 0005.
  - Unchanged from 0005: the executor is idempotent, keyed by the action's identifier, and each transition is written to the audit log (ticket 22).

## Assumptions to verify

- A delayed message sent through `IDbContextOutbox` from the Response Worker survives a restart the way `TriageDue` does in the Pipeline Worker. Ticket 21 keeps a test for it.
