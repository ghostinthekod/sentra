# 0024. Grant access to a tenant through Entra ID app roles

- **Status**: Proposed
- **Date**: 2026-12-07
- **Related**: [0007](0007-isolate-tenants-in-a-shared-database.md), [0013](0013-a-host-lists-and-replays-its-own-dead-letters.md), [0018](0018-keep-the-incident-list-in-the-analyst-module.md); [Sign-in design](../design/sign-in.html)

## Context

Ticket 28: analysts sign in to the web app with a Microsoft identity; the APIs accept only valid tokens, and the tenant in the token limits what is returned. The Ingestion API checks that the caller may post for the tenant in the route.

- A Sentra tenant is a customer organisation of Sentra. It is not the Entra directory the analyst signs in with: one Entra directory (the operator's) holds analysts who work for many Sentra tenants. The token's `tid` claim cannot be the Sentra tenant.
- Entra puts the app roles assigned to a user or to an application's service principal into the `roles` claim of the access token, for delegated and for app-only tokens alike, without claims-mapping policies.
- Every tenant-scoped route names the tenant as `{tenantId}`. The SignalR hubs take the tenant as an argument of `WatchTenant`.
- The dead-letter endpoints are not scoped to a tenant (0013) and are for operators.
- Local runs, the integration tests and the AppHost tests have no Entra directory.

## Decision

We will define one app role per Sentra tenant, valued `tenant:<tenant id>`, plus an `operator` role, on the Sentra API's app registration. The APIs validate Entra access tokens as JWT bearer tokens and allow a tenant-scoped request only when the token's roles include that tenant's role; dead-letter endpoints need the operator role. Authentication is on unless configuration turns it off explicitly, which only the AppHost does, for local runs without a directory, and the end-to-end pipeline tests, whose subject is not who may post.

## Alternatives

### A custom claim with the tenant ids

- **For**: one claim, any number of tenants, no app role per tenant.
- **Against**: needs a claims-mapping policy or a custom claims provider in Entra, which is extra setup outside the repository.

### Entra security groups per tenant

- **For**: membership managed where people already are.
- **Against**: tokens carry group object ids, not names, and overflow to a Graph call above 200 groups; the APIs would need a mapping table.

### Sentra keeps its own table of who may see which tenant

- **For**: no Entra setup beyond sign-in; changes without touching the directory.
- **Against**: a new store and admin screens; the Ingestion API's callers are applications, which would need the same table.

### Off unless configured

- **For**: nothing to set for local runs and tests.
- **Against**: a deployment that forgets the setting is open to anyone. Failing closed costs one explicit setting in the AppHost.

## Consequences

- **Easier**: one policy for every tenant route, whatever the caller: an analyst in the web app or the simulator posting alerts with an app-only token.
- **Harder**: a new Sentra tenant needs a new app role on the registration, and assignment of it. Fine for a handful of tenants; a product with many would move to a custom claims provider.
- **Harder**: the hubs check the tenant in `WatchTenant` themselves, since the tenant is not in the route.
- **Follow-up**: who claimed, closed or decided is still the `analyst` field of the request body. Taking it from the token is a later change.
- **Follow-up**: ticket 33's worker endpoints get the operator role too.

## Assumptions to verify

- Entra v2 access tokens for the API carry assigned app roles in `roles` for both users and service principals. Documented by Microsoft; not tried against a real directory in this project yet, which needs an app registration the user creates.
