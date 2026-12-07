# 0029. Name the analyst from the sign-in, not the request

- **Status**: Proposed
- **Date**: 2026-12-07
- **Related**: [0024](0024-grant-tenants-through-entra-app-roles.md), [0017](0017-write-the-audit-log-from-the-response-actions-domain-events.md); [Sign-in design](../design/sign-in.html), [Analyst module design](../design/analyst.html)

## Context

- Claiming and closing an escalation, and approving or rejecting a held response action, record which analyst did it. The name travels in `EscalationClosed` and `ApprovalDecided`, and the audit log keeps it.
- Until now the request body named the analyst. ADR 0024 made every route need a token whose roles name the tenant, but left the name to the body as a follow-up. So anyone holding a tenant's role could act under any colleague's name, and the audit log would record the wrong person.
- An Entra ID v2.0 access token for a signed-in user carries `oid` (a stable id, a GUID), `preferred_username` (the sign-in name, usually the email address) and `name` (the display name). A token an application gets for itself, such as the simulator's, carries the roles but no user.
- A local run turns sign-in off (ADR 0024): every caller is let in, and nobody is signed in.

## Decision

We will take the analyst from the `preferred_username` claim of the caller's token and ignore any name in the request; a token without one is refused with 403, and a local run, which has no sign-in, names every caller "analyst on a local run".

## Alternatives

### `oid`, the user's object id

- **For**: stable for the life of the account, and unique; the claim Microsoft recommends for keying data on a user.
- **Against**: a GUID in the audit log and on the approvals screen tells a reader nothing without a directory lookup, which the API does not make. Who did it is read by people.

### `name`, the display name

- **For**: the most readable.
- **Against**: not unique: two analysts can share a name, and a user can change theirs.

### Keep the name in the body, checked against the token

- **For**: clients keep sending what they send today.
- **Against**: the body adds nothing once the token decides, and a field the server overrides misleads whoever reads the API description.

## Consequences

- **Easier**: the audit log, `EscalationClosed` and `ApprovalDecided` name whoever really signed in. The web app sends no analyst; the claim, approve and reject requests have no body.
- **Harder**: an application cannot claim, close or decide: only a person can. Renaming a user's sign-in name changes how later actions name them; earlier entries keep the old name.
- **Follow-up**: the design pages, tutorial and user guide describe the name as taken from the sign-in.

## Assumptions to verify

- **Assumed**: Entra puts `preferred_username` in v2.0 access tokens for delegated (user) sign-ins without an optional-claims setting. Check by decoding a token the web app gets on a run with sign-in on; if it is missing, add it as an optional claim on the API's app registration.
