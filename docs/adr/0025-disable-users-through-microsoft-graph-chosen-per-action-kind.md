# 0025. Disable users through Microsoft Graph, with the executor chosen per kind of action

- **Status**: Proposed
- **Date**: 2026-12-07
- **Related**: [0015](0015-run-approval-as-handlers-on-the-response-action.md), [0016](0016-retry-a-failing-executor-with-the-modules-own-delayed-command.md), [0017](0017-write-the-audit-log-from-the-response-actions-domain-events.md); [Response Worker design](../design/response-worker.html)

## Context

Ticket 29: the "disable user" response action is carried out for real, against a test user in a test directory, through Microsoft Graph. Configuration chooses the executor, the audit log records what Graph answered, and credentials never enter the repository.

- The executor port (`IResponseActionExecutor`) answers "carried out" or "could not, because…"; an exception means the answer is unknown and the command is retried (0016).
- Disabling a user in Graph is `PATCH /v1.0/users/{id or userPrincipalName}` with `{"accountEnabled": false}`, which needs the application permission `User.EnableDisableAccount.All` (or `User.ReadWrite.All`). Doing it twice changes nothing the second time.
- Graph has no "isolate device"; that belongs to Defender for Endpoint, which this project has no test tenant for.
- The Response Worker runs locally under the AppHost and later on Container Apps, which offers a managed identity.
- The project has one test directory at most, and a mistake there must not disable a real person.

## Decision

We will carry out "disable user" with an executor that calls Microsoft Graph over a typed `HttpClient`, with tokens from Azure.Identity: a client secret from configuration when directory, client id and secret are all given, the worker's managed identity otherwise (user-assigned when only a client id is given). Configuration chooses the executor for each kind of action (`Response:Execution:DisableUser` is `Simulated` or `Graph`; `IsolateDevice` stays `Simulated`). The directory is one tenant's environment, named in `Response:Graph:Tenant`, and the Graph executor acts only on that tenant's actions and on users named in `Response:Graph:AllowedUsers`, answering "could not" for any other. What Graph answered goes into the executed action's audit entry.

## Alternatives

### The Microsoft Graph SDK

- **For**: typed requests, built-in retry handler, the documented way.
- **Against**: a large dependency for one PATCH; its own retry policy would sit beside 0016's. Tests would fake the SDK's request adapter rather than plain HTTP.

### One switch for the whole executor (Simulated or Graph)

- **For**: one setting.
- **Against**: Graph cannot isolate a device, so choosing Graph would make every isolation fail. Per kind lets the real executor grow one kind at a time.

### `DefaultAzureCredential` when no secret is given

- **For**: one credential that works on a developer machine and in Azure.
- **Against**: on a developer machine it quietly signs in as whoever is logged in to the Azure CLI or Visual Studio, so a run could act with the developer's own rights. An explicit secret or managed identity says who acts.

### No tenant check on the directory

- **For**: one directory per deployment makes it obvious.
- **Against**: Sentra is multi-tenant and one worker serves every tenant; an action of tenant A must not change tenant B's directory. One setting fails closed.

### No list of allowed users

- **For**: what a product would do; the guardrail policy and protected entities already decide which actions run.
- **Against**: this is a learning project with a test directory; a wrong entity id from a simulated scenario must not reach a real account. Failing closed costs one setting. A product drops the list.

## Consequences

- **Easier**: the audit log shows what the tenant's environment answered, and a local run can try Graph for real by setting the app registration's three values in the Response Worker's user secrets, with the tenant and allowed users in its configuration.
- **Harder**: the executor's answer carries a description when it carried the action out, and the domain event `ResponseActionExecuted` carries it to the audit entry; the contract message is unchanged.
- **Harder**: Graph answers are mapped by hand: 2xx carried out; any other 4xx could not (404 user unknown, 403 permission missing, 401 token refused, 400 request refused), so the action fails after its attempts (0016); 408, 429 and 5xx throw, so the answer is unknown and the command is retried.
- **Must hold elsewhere**: the Graph credential is registered under the `Graph` key, so another Azure client added to the worker asks for its own credential instead of signing in as the Graph identity.
- **Must hold elsewhere**: the client secret lives in user secrets or a Key Vault reference, never in `appsettings*.json`; in Azure the worker's managed identity gets the Graph permission (ticket 30).

## Assumptions to verify

- `PATCH /users/{userPrincipalName}` with `accountEnabled: false` answers 204 for a user that exists and 404 for one that does not. From Microsoft's Graph documentation; not yet tried against a real directory in this project, which needs a test directory and an app registration the user creates.
