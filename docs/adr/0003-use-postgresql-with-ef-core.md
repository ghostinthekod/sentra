# 0003. Use PostgreSQL with EF Core as the store

- **Status**: Accepted
- **Date**: 2026-12-04
- **Related**: [0002](0002-use-wolverine-for-messaging.md), [0007](0007-isolate-tenants-in-a-shared-database.md), [whiteboard](https://claude.ai/artifact/6ZJUQRbryvk2ymuEBpgU2u)

## Context

Each module stores aggregates and must commit a state change together with its outgoing events (the outbox). The data is relational: incidents own alerts, response actions reference incidents, and metrics are aggregated per tenant. The store has to run locally in a container and as a managed service in Azure.

## Decision

We will use one PostgreSQL database with a schema per module, accessed through EF Core, with the outbox and inbox tables in the same database so they share the transaction.

## Alternatives

### Azure Cosmos DB

- **For**: Microsoft-native; partition-per-tenant maps well to multi-tenancy; scales horizontally.
- **Against**: no cross-document transaction across partitions, so the outbox needs the change feed; a second data model to learn; a local emulator with gaps.

### SQL Server

- **For**: the default in many .NET shops; first-class EF Core support.
- **Against**: heavier local container and licensing; no advantage for this workload over PostgreSQL.

## Consequences

- **Easier**: a transactional outbox is one `SaveChanges`; integration tests run against the real engine through Testcontainers; familiar SQL.
- **Harder**: one database is a shared failure point and, under load, likely the first bottleneck.
- **Follow-up**: a module reads and writes only its own schema; an architecture test and code review guard this. Migrations are per module.

## Notes from the build

- Each module keeps EF Core's migration history table in its own schema, so no table is shared between modules.
- A host applies its module's migrations when it starts. That is simple while one replica of each host runs. With several replicas starting together on Container Apps (ADR 0006) it becomes a race; revisit before the Azure deployment (ticket 30).
- EF Core stays on the 10 line while the project targets .NET 10: EF Core 11 and its Npgsql provider require .NET 11.
- Wolverine's own tables (inbox, outbox, dead letters, nodes) live in a schema per host: `wolverine_ingestion`, `wolverine_incidents`. With one shared schema, a host's recovery of stored messages could pick up messages that belong to another host. That risk was reasoned, not observed; the schema split is covered by a test per host that no table lies outside its schemas.
