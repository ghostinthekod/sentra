# 0011. Keep escalations in an Analyst module

- **Status**: Accepted
- **Date**: 2026-12-05
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0002](0002-use-wolverine-for-messaging.md), [0007](0007-isolate-tenants-in-a-shared-database.md), [0009](0009-give-each-domain-its-own-tenant-id.md), [Analyst design](../design/analyst.html)

## Context

A suspicious verdict hands an incident to a human analyst. From then on the work is the analyst's: they see the escalation in a list, claim it so that colleagues know it is taken, and close it with an outcome. Two claims at the same moment must give one winner.

The Pipeline Worker has no HTTP endpoint and is scaled by Kafka partitions. The Analyst API is the host people reach, and it is scaled by requests. Modules talk to each other only through messages in `Sentra.Contracts`, and a transaction changes one aggregate.

An incident and its triage change for reasons of their own: alerts join, a new verdict replaces the old. Claiming and closing change for other reasons and at other moments, by other actors.

## Decision

We will keep escalations in a new module, Analyst, with its own schema `analyst` and the Analyst API as its host. The Incidents module only announces `IncidentEscalated` on `sentra.incidents`; the Analyst module consumes it and owns the `Escalation` aggregate, which analysts later claim and close.

## Alternatives

### Escalation as a second aggregate inside the Incidents module

- **For**: one module fewer; the escalation is created in the same database transaction's outbox flow as the verdict.
- **Against**: the Analyst API would then have to write to the Incidents module's tables or call the Pipeline Worker, which has no endpoint. Either breaks "modules talk only through messages".

### Escalation as state of the incident (a status and an analyst on `Incident`)

- **For**: the simplest model; one row tells the whole story.
- **Against**: an analyst's claim and a due triage would compete for the same aggregate and version, and a transaction of the Analyst API would change an aggregate another host owns.

### The Analyst API reads the incidents schema and keeps nothing itself

- **For**: no consumer, no second copy of the data.
- **Against**: it has nowhere to record a claim or an outcome, and it couples the API to another module's tables.

## Consequences

- **Easier**: claiming and closing are plain changes to one small aggregate with its own concurrency token. The API scales and deploys apart from the pipeline.
- **Harder**: the list is eventually consistent: an escalation appears after the message is consumed. The escalation holds a copy of what the analyst needs to see (entity, reasons, confidence), which does not follow later changes of the incident.
- **Follow-up**:
  - `IncidentEscalated` is announced once per incident; the Analyst module still treats a second one for the same incident as already handled.
  - The Analyst module follows the layers of the other modules with domain logic, and the architecture tests cover it.
  - Every escalation and every query carries a `TenantId`; the tenant comes from the request path until analysts sign in with Entra ID (ticket 28).
  - `CLAUDE.md` names Incidents and Response as the modules with domain logic; Analyst joins them.

## Assumptions to verify

- A web host can run Wolverine's Kafka listener next to its HTTP endpoints as the Ingestion API runs its publisher. Checked by the integration tests of this module.
