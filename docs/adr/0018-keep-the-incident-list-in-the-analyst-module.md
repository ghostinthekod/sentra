# 0018. Keep the incident list in the Analyst module

- **Status**: Accepted
- **Date**: 2026-12-06
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0007](0007-isolate-tenants-in-a-shared-database.md), [0011](0011-keep-escalations-in-an-analyst-module.md), [0014](0014-keep-shared-looking-types-as-a-copy-per-module.md); [Incident list design](../design/incident-list.html)

## Context

The web app shows a tenant's incidents in a list that changes while the user watches (ticket 23). No host can list a tenant's incidents today.

- The incidents live in the Incidents module, whose host is a worker without an HTTP endpoint. Modules talk only through messages (project rule), so no other host may read its tables.
- The Incidents module already announces what happens to an incident on `sentra.incidents`: opened, triaged, auto-resolved, escalated.
- The Analyst API already listens to that topic, keeps escalations in its own schema, and is the one API the web app talks to for everything a person sees (0011).
- A Projections module is planned for per-tenant metrics (ticket 26). It does not exist yet.
- A live list needs a push to open browsers at the moment the list changes. The host that learns of the change is the one that can push without another hop.

## Decision

We will keep the incident list in the Analyst module: the Analyst API listens to the incident facts, keeps its own small record per incident in the `analyst` schema, serves the list over HTTP, and pushes each change to the browsers of that tenant through a SignalR hub in the same host.

## Alternatives

### A Projections module builds the list now

- **For**: reading is split from deciding; the Analyst API stays about escalations and approvals; it is where ticket 26 goes anyway.
- **Against**: a new host before its own ticket, and a hop more before a browser hears of a change: the projection would have to tell the API to push.

### The Incidents module serves the list itself

- **For**: no copy of the data; the list is exactly what the module knows.
- **Against**: the Pipeline Worker becomes a web host, and the web app talks to a third API. What the list shows about an escalation (open, closed with an outcome) lives in the Analyst module, so the Incidents module would need that copied back.

## Consequences

- **Easier**: one API and one hub for the web app. The list can show the escalation's state without a message, because both are in one schema.
- **Harder**: the Analyst module keeps a copy of part of each incident, which lags the Incidents module by the time a message takes. The module now has a third responsibility beside escalations and approvals; if the list grows into search or history it should move to the Projections module.
- **Follow-up**:
  - The Analyst module's `Incident` is its own type (0014) and holds only what the list shows.
  - The table has the tenant query filter and a test for it (0007).
  - A push reaches only the browsers connected to the replica that handled the message. Running more than one replica of the Analyst API needs a SignalR backplane; until then the app's reload after a reconnect is the net.

## Assumptions to verify

- One replica of the Analyst API is enough until deployment (ticket 30), where a backplane or Azure SignalR Service is chosen.
