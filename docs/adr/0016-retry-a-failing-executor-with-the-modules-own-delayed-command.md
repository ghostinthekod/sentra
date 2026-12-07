# 0016. Retry a failing executor with the module's own delayed command, counted by the response action

- **Status**: Accepted
- **Date**: 2026-12-06
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0002](0002-use-wolverine-for-messaging.md), [0010](0010-handlers-commit-through-a-unit-of-work-port.md), [0015](0015-run-approval-as-handlers-on-the-response-action.md); [Execution design](../design/execution.html)

## Context

An approved response action is carried out by an executor behind a port (ticket 22). The executor can fail: the tenant's environment does not answer, or refuses. The ticket asks that a failing executor is retried and that, when the retries are used up, the action is marked failed.

- 0002 names Wolverine as the tool for retries, and the Response Worker already uses its policies for exceptions: a few quick retries, then the message is set aside as a dead letter.
- "Failed" is a state of the response action in the glossary. Other modules hear about it, and the audit log must hold each attempt.
- A failure the executor reports is an expected outcome. The project rule is that expected outcomes are return values or events, and exceptions are for broken invariants.
- 0015 already has the module send itself a delayed command, stored in PostgreSQL through the unit-of-work port, for the approval timeout. A test shows it survives a restart.
- 0001 forbids replaying `sentra.responses` into a live executor.

## Decision

We will have the executor answer a failure as a return value, have the `ResponseAction` count the failed attempts and become `Failed` at its limit, and ask again by sending the module's own command `ExecuteResponseAction` after a pause, in the transaction that stores the counted attempt. The same command, without a pause, is what starts the execution when an action becomes approved. Wolverine's retry policy stays for exceptions only.

## Alternatives

### Wolverine's retry policy for a failing executor, and a failure handler that marks the action failed

- **For**: less code; 0002 already chose Wolverine for retries; pauses are configuration.
- **Against**: "retries used up" would be a state of a message, not of the action. The aggregate could not say how often it was tried, each attempt would leave no audit entry, and marking the action failed would be a second transaction started from an error path. The executor would have to throw for an expected outcome.

### Execute on reading `ResponseActionApproved` from the topic

- **For**: one trigger, visible on the topic.
- **Against**: a replay, or a consumer group that starts at the oldest message, would carry out real actions again (0001). The worker would depend on reading its own announcement.

## Consequences

- **Easier**: the action's row says how often it was tried and how it ended. Each attempt is a domain event and so an audit entry. A retry survives a restart, because the command waits in PostgreSQL.
- **Harder**: two retry mechanisms exist in one host, and a reader must know which is for what: the aggregate's count for a failure the executor reports, Wolverine's policy for an exception. The number of attempts and the pauses are constants in code.
- **Follow-up**:
  - The executor port answers a failure and throws only when the answer is unknown. It is idempotent, keyed by the action's id (0015), because a command can be delivered twice.
  - The handler executes only an action the aggregate says is approved; a command for any other action changes nothing.
  - Two deliveries of the command at the same moment are settled by the version column (0015). With a failing executor each of them can count an attempt, so the limit can be reached in fewer pauses; the limit itself and the single execution hold.
  - An executor that throws until Wolverine gives up leaves the action approved and the command as a dead letter, for an operator to replay.

## Assumptions to verify

- Three attempts, with pauses of two and four seconds, are first values. A real executor (ticket 29) will show what its failures look like and how long to wait.
