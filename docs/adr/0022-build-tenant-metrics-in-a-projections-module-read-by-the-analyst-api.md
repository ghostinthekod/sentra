# 0022. Build tenant metrics in a Projections module whose read side the Analyst API hosts

- **Status**: Proposed
- **Date**: 2026-12-07
- **Related**: [0021](0021-commit-on-the-handlers-own-message-context.md), [0001](0001-use-kafka-for-module-events.md), [0002](0002-use-wolverine-for-messaging.md), [0007](0007-isolate-tenants-in-a-shared-database.md), [0018](0018-keep-the-incident-list-in-the-analyst-module.md); [Projection Worker design](../design/projection-worker.html)

## Context

Ticket 26 asks for per-tenant numbers (incidents opened, verdicts by kind, time to verdict), built by the Projection Worker from the event stream and served by the Analyst API.

- Modules talk to each other only through messages. No module reads another module's tables.
- The Analyst API is the one API the web app talks to for what a person sees (0011, 0018). The Projection Worker has no HTTP endpoint.
- 0018 kept the incident list in the Analyst module and named the Projections module as the place for numbers and history.
- The numbers must be rebuildable from the start of the topics with the same result, and a redelivered event must not count twice.
- The durable inbox skips a message whose envelope id it has seen. Rows it marks handled are deleted after a while, so it is a guard against quick redelivery, not a permanent one.
- An architecture test lets a host reference only its own module.

## Decision

We will add a thin Projections module, `Sentra.Projections`, that owns the schema `projections`. Its write side runs in a new host, the Projection Worker. Its read side, a query and an endpoint group, is composed into the Analyst API host, which serves it without the Analyst module knowing it. The read model stores one row per incident, written idempotently by incident id, and the numbers are computed from those rows when they are read.

## Alternatives

### The Analyst module counts, as it keeps the incident list

- **For**: no new module or host; the Analyst API already hears every incident fact.
- **Against**: a fourth responsibility for the Analyst module, which 0018 already called the point to move numbers out. The ticket names the Projection Worker.

### The Projection Worker serves its own HTTP endpoint

- **For**: the host runs only its own module; the existing host rule holds as written.
- **Against**: the web app talks to a third API, and the worker becomes a web host. Ticket 31 adds an HTTP port to the workers for probes, but serving the web app is a larger step.

### The Analyst API asks the Projection Worker over HTTP

- **For**: each module stays in its own process.
- **Against**: synchronous calls between modules, which the architecture rules out; the Analyst API fails when the worker is down.

### Counters incremented per event

- **For**: a read is one row per tenant.
- **Against**: a counter cannot tell a redelivered event from a new one once the inbox has forgotten it; a rebuild that meets an already-counted event doubles it. Rows per incident make a second write of the same event a no-op.

## Consequences

- **Easier**: a rebuild is: stop the worker, drop the `projections` and `wolverine_projections` schemas, start it with a new consumer group (`Projections:ConsumerGroup`). The numbers are exact whatever the redelivery.
- **Harder**: the Analyst API host references two modules. The host rule in the architecture tests gets an exception for the Projections module's read side, and a test that the Analyst module's own projects do not reference it.
- **Harder**: a read groups the tenant's incident rows. That is cheap for the volumes of this project; a tenant with millions of incidents would need a summary table kept beside the rows.
- **Harder**: a rebuild reads only what Kafka still holds. `sentra.incidents` keeps the broker's default retention (seven days unless set), and Event Hubs caps retention too (ticket 30). A rebuild after that ends with the numbers of the events still retained, not all-time numbers. Unlimited retention on the topic was not chosen: it is a change to the Incidents module's topic and is not available on every Kafka endpoint Sentra targets.
- **Departs from [0021](0021-commit-on-the-handlers-own-message-context.md) on purpose**: the Projections handler saves its row and leaves the inbox mark to Wolverine's own step, instead of one transaction for both. Its writes are idempotent and it publishes nothing, so a fact handled again after a crash between the two steps changes nothing.
- **Follow-up**: the read model table has the tenant query filter and a test for it (0007). The Teams notification on the design page stays for a later ticket.

## Assumptions to verify

- The Projection Worker and the Analyst API both apply the Projections migrations at start. Ticket 31 found that EF Core's own migration lock does not keep hosts apart; both now migrate under the shared advisory lock (`MigrateOneAtATimeAsync`), tested with Pipeline Worker replicas.
- Wolverine starts a Kafka listener with no handler for most of the message types on a topic and passes those over, as the other hosts do. Checked by the integration tests of this ticket.
