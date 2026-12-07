# 0007. Isolate tenants by a tenant identifier in a shared database

- **Status**: Accepted
- **Date**: 2026-12-04
- **Related**: [0003](0003-use-postgresql-with-ef-core.md), [0004](0004-triage-incidents-with-an-llm-agent.md), [whiteboard](https://claude.ai/artifact/6ZJUQRbryvk2ymuEBpgU2u)

## Context

Sentra serves several tenants, and one tenant's alerts, incidents and actions must never be visible to another. This is the central safety property of a managed security service. The project runs on one PostgreSQL database (see 0003) with a handful of simulated tenants. Isolation has to hold in queries, in messages, in the LLM agent's tools, and in the API.

## Decision

We will keep all tenants in one database, with a `TenantId` on every aggregate, table and message, enforced by an EF Core global query filter and by checking the caller's tenant claim against the tenant in the route.

## Alternatives

### Database per tenant

- **For**: the strongest isolation; a tenant can be backed up, moved or deleted alone.
- **Against**: migrations and connections multiply per tenant; far more operations work than a few simulated tenants justify.

### Schema per tenant

- **For**: isolation at the schema boundary without separate databases.
- **Against**: collides with schema-per-module (0003); migrations still multiply.

## Consequences

- **Easier**: one schema to migrate; cross-tenant operational metrics are a simple query.
- **Harder**: a single missed filter leaks data. Isolation depends on code being correct everywhere.
- **Follow-up**:
  - `TenantId` is a strongly typed identifier and a required constructor argument of every aggregate.
  - Kafka messages are keyed by tenant + entity and carry the tenant in the envelope.
  - The triage agent's tools are bound to the tenant by our code.
  - Integration tests assert that a query as tenant A never returns tenant B's rows.
  - PostgreSQL row-level security is a stretch goal as a second line of defence.
