# 0017. Write the audit log from the response action's domain events, in the action's transaction

- **Status**: Accepted
- **Date**: 2026-12-06
- **Related**: [0007](0007-isolate-tenants-in-a-shared-database.md), [0010](0010-handlers-commit-through-a-unit-of-work-port.md), [0015](0015-run-approval-as-handlers-on-the-response-action.md); [Execution design](../design/execution.html)

## Context

0015 requires that each transition of a response action is written to an audit log. Ticket 22 asks that the log holds who or what decided, when, and the result, per tenant.

- A response action already raises a domain event for every step of its life: held, approved, blocked, expired, each failed attempt, executed, failed.
- Four handlers change a response action. Each commits through the unit-of-work port (0010), which stores the action and its outgoing messages in one transaction.
- An audit entry that exists without its step, or a step without its entry, makes the log useless as evidence.
- The log is read rarely and by people; nothing in the system decides from it.

## Decision

We will turn every domain event of a response action into one audit entry and add it, through an add-only port, in the transaction that stores the step. Every handler commits through one application class, `ResponseActionTransitions`, which derives the audit entries, the messages to other modules and the module's own commands from the action's events.

## Alternatives

### Rows written by the unit of work from EF Core's change tracker

- **For**: nothing to forget; no translation code.
- **Against**: it would log column changes, not steps a domain expert would name, and who acted is not in the change tracker.

### A consumer of `sentra.responses` writes the log

- **For**: the worker's transaction stays small; the log could live in another module.
- **Against**: the entry is written after the step, and can be missing when it is needed. A failed attempt is not announced on the topic, and the analyst's id is only inside a reason text there.

### Each handler adds its own entry

- **For**: explicit; no shared class.
- **Against**: a fifth handler can forget, and no test of the other four would notice.

## Consequences

- **Easier**: a step and its entry are stored together or not at all. A new domain event without an audit translation throws at its first use, so it cannot be forgotten silently.
- **Harder**: every event that should name a person must carry that person; `ResponseActionApproved` and `ResponseActionBlocked` gained the analyst for this. The audit log grows inside the worker's transaction and schema.
- **Follow-up**:
  - `audit_entries` has the tenant query filter (0007) and a test for it.
  - The port offers adding only. The store numbers the entries, and that number is their order.
  - No handler uses the unit-of-work port directly; it commits through `ResponseActionTransitions`.

## Assumptions to verify

- Append-only is a property of the port, not of the database. A database role that cannot update or delete the table would enforce it; that belongs to deployment (ticket 30).
- Two entries added in one save are inserted in the order they were added. A test asserts it for the last failed attempt and the failure that follows.
