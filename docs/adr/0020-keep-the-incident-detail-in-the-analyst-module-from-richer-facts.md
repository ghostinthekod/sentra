# 0020. Keep the incident detail in the Analyst module, from richer incident facts

- **Status**: Accepted
- **Date**: 2026-12-06
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0004](0004-triage-incidents-with-an-llm-agent.md), [0014](0014-keep-shared-looking-types-as-a-copy-per-module.md), [0018](0018-keep-the-incident-list-in-the-analyst-module.md); [Incident detail design](../design/incident-detail.html)

## Context

Opening an incident in the web app shows its alerts, the verdict with its reasons, each lookup the triage agent made with what came back, and whether the rules decided in the agent's place (ticket 24).

- All of that exists only in the Incidents module's schema. Its host, the Pipeline Worker, has no HTTP endpoint, and modules talk only through messages (project rule).
- The Analyst API is the one API the web app reads from, and it already keeps a small record per incident for the list (0018).
- `IncidentTriaged` carries verdict, confidence and reasons, but not the trail and not who decided. No fact tells which alerts an incident holds beyond the id of the first.
- Facts about one entity share a key on `sentra.incidents`, so a consumer hears them in order.
- A trail holds what lookups returned: lists of sign-ins and past incidents. Kafka's default limit for one message is 1 MB.

## Decision

We will have the Pipeline Worker say more on `sentra.incidents`, and the Analyst module keep the incident detail from it: `IncidentTriaged` also carries the trail and whether the agent or the rules decided, and a new fact, `AlertJoinedIncident`, is published for every alert of an incident, the first included, with what the detail shows of it.

## Alternatives

### The Pipeline Worker serves the detail over HTTP

- **For**: no copy of the data, no larger messages, the detail is exactly what the module knows.
- **Against**: the worker becomes a web host, the web app gets a third API to call, and sign-in (ticket 28) has to protect it as well. A list from one API and its detail from another can disagree for a moment in ways a user sees.

### The Analyst API reads the Incidents schema

- **For**: least code.
- **Against**: breaks the rule that a module owns its schema. A change to the Incidents tables could break the Analyst API without a contract saying so.

### A fact per alert only for later alerts, and the first alert's content on `IncidentOpened`

- **For**: one message less per incident.
- **Against**: the consumer learns of alerts in two shapes. One fact per alert is one handler and one rule.

## Consequences

- **Easier**: the detail is served by the API that serves the list, from one record, behind one sign-in. Other consumers, such as the projections (ticket 26), get the alerts of an incident without asking anyone.
- **Harder**: a second copy of alerts, reasons and trail in the `analyst` schema. `IncidentTriaged` grows by the trail. A consumer that started after an incident's facts shows that incident without its alerts or trail.
- **Follow-up**:
  - `IncidentTriaged` keeps its message identity; the new fields are added, so an older message still reads, with an empty trail and no word on who decided.
  - The Incidents domain raises `AlertJoinedIncident` for the first alert too.
  - The glossary needs words for the trail, a lookup and the rules deciding in the agent's place; only the user edits `CLAUDE.md`.

## Assumptions to verify

- A triaged fact with a full trail stays well under 1 MB. The number of lookups per triage is bounded (`LookupBudget`); the size of a lookup's result is not measured yet. To check: log or assert the serialized size in the Incidents integration tests with the largest staged lookups.
