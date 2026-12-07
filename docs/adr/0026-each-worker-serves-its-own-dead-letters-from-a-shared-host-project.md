# 0026. Each worker serves its own dead letters, from one shared host project

- **Status**: Proposed
- **Date**: 2026-12-07
- **Related**: answers the open follow-up of [0013](0013-a-host-lists-and-replays-its-own-dead-letters.md); [0014](0014-keep-shared-looking-types-as-a-copy-per-module.md), [0024](0024-grant-tenants-through-entra-app-roles.md), [0003](0003-use-postgresql-with-ef-core.md); [Pipeline Worker](../design/pipeline-worker.html), [Response Worker](../design/response-worker.html)

## Context

0013 lets a host list and replay only the dead letters of its own Wolverine message store, and left open how the dead letters of the Pipeline Worker and the Response Worker reach a person. On 2026-12-06 the user chose, out of three options (an endpoint per worker, hosts announcing dead letters as messages, leaving it), an endpoint per worker (ticket 33).

- The workers are generic hosts today, with no HTTP port. Ticket 31 (Kubernetes) and ticket 30 (Container Apps) need one on every host for health probes.
- The Analyst API already has the port `IDeadLetterBox`, its Wolverine-backed implementation and the `/dead-letters` endpoints, about 60 lines over three projects. Two more hosts would make three copies.
- 0014 keeps types that look shared as a copy per module, and says to look again "when a type needs behaviour that must be the same in every module". Listing and replay are host plumbing over Wolverine, with no domain rule in them, and an operator expects the same answer from every host.
- Sign-in (0024) gives an `operator` app role; dead letters are not scoped to a tenant and their reasons can carry a tenant's data, so only an operator may see them.

## Decision

We will give the Pipeline Worker and the Response Worker an HTTP port, and serve each worker's own dead letters there at `/dead-letters` and `/dead-letters/{id}/replay`, open to the operator role only. The port, its Wolverine implementation and the endpoints move out of the Analyst module into one shared host project, `Sentra.DeadLetters`, which every host that listens to Kafka references and which knows no module.

## Alternatives

### A copy per host, as 0014 does for domain types

- **For**: follows 0014 to the letter; each host can change its copy alone.
- **Against**: there is nothing a host would change: the endpoints, the newest-first order and "replay answers 202 or 404" must be the same everywhere, and the operator-only rule is a security rule that must not be forgotten in one copy. Three copies of plumbing drift for no gain.

### The shared code in `Sentra.ServiceDefaults`

- **For**: no new project; every host references it already.
- **Against**: ServiceDefaults would depend on Wolverine, and the Ingestion API, which keeps no inbox, would carry it. One project per responsibility.

### One operator API that calls the workers

- **For**: one address for an operator.
- **Against**: a fifth host, and still an endpoint on each worker behind it. The web app can call each worker later if an operator screen is wanted.

## Consequences

- **Easier**: an operator sees every worker's dead letters with Wolverine's own interface, and no host touches another's store (0003, 0013). The HTTP port is there for health probes (tickets 30 and 31).
- **Harder**: the workers are web hosts now (Kestrel, sign-in settings); the AppHost gives each an HTTP endpoint and the sign-in settings.
- **Must hold elsewhere**: `Sentra.DeadLetters` references only `Sentra.ServiceDefaults` among Sentra projects; an architecture test checks it. A host maps the endpoints through the shared method, which requires the operator policy itself.
- **Follow-up**: the Projection Worker has dead letters too; it gets the same endpoints when it gets its HTTP port (ticket 31).

## Assumptions to verify

- Replay after an unclean stop in `Balanced` durability mode, as in 0013: still not tested.
