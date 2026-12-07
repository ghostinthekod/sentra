# 0009. Give each domain its own TenantId type

- **Status**: Accepted
- **Date**: 2026-12-04
- **Related**: [0007](0007-isolate-tenants-in-a-shared-database.md), [Incidents design](../design/incidents.html)

## Context

Every aggregate carries a strongly typed `TenantId` (0007). A Domain project may reference nothing outside the base class library, and an architecture test enforces that. The only `TenantId` so far lives in `Sentra.Contracts`, because messages carry it. `Sentra.Contracts` references WolverineFx for the `[MessageIdentity]` attribute, and it is the published language between modules, so a Domain project cannot reference it without breaking the rule. The Incidents domain needs a `TenantId` now; the Response domain will need one later.

## Decision

We will declare a `TenantId` value object inside each Domain project that needs one. The Application layer translates between the contract's `TenantId` and the domain's at the edge of a use case.

## Alternatives

### A shared kernel project referenced by Contracts and by every Domain

- **For**: one `TenantId` type in the whole solution; no translation.
- **Against**: it changes the standing rule "Domain references nothing outside the base class library" and its test, and a shared kernel tends to collect more types over time. Worth revisiting if a third shared value object appears.

### Let Domain reference Sentra.Contracts

- **For**: no new type, no translation.
- **Against**: the domain would depend on the message format and, through it, on WolverineFx. A change to a message could then break domain code.

### Use a plain string in the domain

- **For**: nothing to translate.
- **Against**: breaks the rule that identifiers are strongly typed; a tenant id and an entity id could be swapped unnoticed.

## Consequences

- **Easier**: each domain stays free of outside references; the architecture test stays as it is.
- **Harder**: two types share one name, so a file in the Application layer that uses both needs an alias. The length limit (100) is stated in two places.
- **Follow-up**:
  - The translation lives in one place per module, in the Application layer.
  - When the Response domain gets its own `TenantId`, the two domain types are compared; if they are identical, the shared kernel alternative is reconsidered in a new ADR.
