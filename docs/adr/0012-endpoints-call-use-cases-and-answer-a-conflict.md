# 0012. Endpoints call use cases and answer a conflict

- **Status**: Accepted
- **Date**: 2026-12-05
- **Related**: [0002](0002-use-wolverine-for-messaging.md), [0010](0010-handlers-commit-through-a-unit-of-work-port.md), [0011](0011-keep-escalations-in-an-analyst-module.md), [Analyst design](../design/analyst.html)

## Context

Until now every use case in an Application layer started from a message, and `CLAUDE.md` describes use cases as message and command handlers. Claiming and closing an escalation start from an HTTP request instead: an analyst waits for the answer, and the answer may be a refusal ("already claimed by Alice").

Two analysts can act on one escalation at the same moment. The escalation has a version as concurrency token, so the second save fails. For a message handler that failure is an error to retry (the Pipeline Worker retries `DbUpdateConcurrencyException`). For a request it is an expected outcome that needs an answer.

Closing changes the escalation and publishes `EscalationClosed`; both must happen or neither. Wolverine discovers handlers by name (`*Handler`, `Handle`) in the Application assembly.

## Decision

We will write a use case that starts from an HTTP request as a plain Application class (`ClaimEscalationUseCase`, `CloseEscalationUseCase`) that the endpoint calls directly. It commits through `IAnalystUnitOfWork.TryCommitAsync(messages, ct)`, which answers false on a concurrency conflict; the use case then reads the aggregate again and lets it give the answer.

## Alternatives

### A Wolverine command handler, invoked from the endpoint through `IMessageBus.InvokeAsync`

- **For**: one shape for every use case, as `CLAUDE.md` words it; Wolverine's retry policies and middleware apply.
- **Against**: the endpoint would depend on Wolverine's bus for an in-process call, and a refusal would have to travel back as a response message. A retry policy would hide the conflict the caller needs to hear about.

### Retry the whole use case on a conflict

- **For**: no second code path; the retry reads the new state and the aggregate answers.
- **Against**: a loop in the use case or a policy around it, for a case that needs one more read. Reading again once does the same.

### Map a conflict to a fixed answer without reading again

- **For**: the least code.
- **Against**: wrong when the same analyst's request arrives twice at the same moment: the analyst who has the escalation would be refused. Found in review, and it puts a domain decision in the use case.

## Consequences

- **Easier**: a refused claim or close is a return value all the way to the endpoint. The use cases need no Wolverine type and are tested through the API.
- **Harder**: there are two shapes of use case, and the name decides discovery: a class named `*Handler` in an Application assembly becomes a message handler. A use case called by an endpoint gets no retry and no dead letter; what goes wrong is the caller's answer.
- **Follow-up**:
  - `IEscalationRepository.RefreshAsync` reads the tracked aggregate again after a conflict.
  - Message handlers keep committing as ADR 0010 says; `TryCommitAsync` is for use cases that answer a caller.
  - `CLAUDE.md` describes Application use cases as message and command handlers; use cases called by an endpoint join them.

## Assumptions to verify

- None open. Checked by `tests/Sentra.Tests.Analyst`: a save through `IDbContextOutbox` outside a message handler stores the escalation and the message together, and a save refused for its version publishes nothing (`Of_two_closes_at_the_same_moment_one_wins_and_only_its_outcome_is_published`). The spike `OutboxTests` shows the same for a failed insert.
