# 0014. Keep types that look shared as a copy per module

- **Status**: Accepted
- **Date**: 2026-12-05
- **Related**: answers the follow-ups of [0009](0009-give-each-domain-its-own-tenant-id.md) and [0010](0010-handlers-commit-through-a-unit-of-work-port.md); [Response design](../design/response.html)

## Context

0009 gave each domain its own `TenantId` and asked for a second look once the Response domain had one. 0010 said that `OutgoingMessage` moves to a shared place when a second module copies it. With the Response module both conditions are met:

- `TenantId` exists in the Incidents, Analyst and Response domains. The Incidents and Response copies are the same apart from the namespace. The Analyst copy adds `IsValid`, which its endpoints use to answer a wrong tenant instead of throwing.
- `Entity` and `EntityKind` exist in the Incidents and Response domains, the same apart from the namespace. The Analyst domain has its own.
- `OutgoingMessage` exists in three Application projects. The Incidents copy also carries a delay, for the message it sends to itself; the Analyst and Response copies are the same.

Standing rules: a Domain project references nothing outside the base class library, and an architecture test enforces it. Modules talk to each other only through messages in `Sentra.Contracts`. An abstraction is introduced by its second use or by a layer boundary.

Each copy is 15 to 25 lines. A module's copy changes when that module's needs change: Analyst added `IsValid`, Incidents added the delay.

## Decision

We will keep `TenantId`, `Entity` and `OutgoingMessage` as a copy in each module that needs them. A type is shared between modules only as a message in `Sentra.Contracts`.

## Alternatives

### A shared kernel project for the domain value objects

- **For**: one `TenantId` and one `Entity` in the solution; the length limits are stated once; no translation between two domain types of the same name.
- **Against**: it changes the rule that a Domain project references nothing outside the base class library, and its test. The three `TenantId` copies have already drifted (`IsValid`), so the shared type would carry what only one module uses. Every module would be rebuilt and retested for a change one of them asked for.

### A shared project for `OutgoingMessage` only

- **For**: follows 0010's follow-up as written; the Application layer has no rule against a shared reference.
- **Against**: the copies differ (the delay), so the shared record would be the widest of them. A project for one record of fifteen lines costs more to keep than the copies do.

### Move the types into `Sentra.Contracts`

- **For**: `Sentra.Contracts` already has a `TenantId`, and every Application project references it.
- **Against**: 0009 rejected it for the domain: the domain would depend on the message format and on WolverineFx. `OutgoingMessage` is not part of the published language between modules.

## Consequences

- **Easier**: a module can be read, changed and tested alone; the dependency rules and their tests stay as they are; a module's copy can grow what that module needs.
- **Harder**: the limits (100 characters for a tenant id, 200 for an entity id) are stated once per module and can drift apart. A fix to one copy has to be carried to the others by hand.
- **Follow-up**:
  - Each domain's copy has its own guard tests, so a drifting limit shows up as a failing test in that module.
  - The limits of the messages in `Sentra.Contracts` are the ones other modules rely on; a domain must accept every value its contract accepts.
  - This is looked at again when a type needs behaviour that must be the same in every module, not only the same shape.
