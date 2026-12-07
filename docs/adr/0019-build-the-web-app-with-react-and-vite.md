# 0019. Build the web app with React, TypeScript and Vite

- **Status**: Accepted
- **Date**: 2026-12-06
- **Related**: [0006](0006-host-on-azure-container-apps.md); [React web app](../design/web-app.html), [Incident list design](../design/incident-list.html)

## Context

Sentra needs a screen for a person: fire a test alert, watch incidents, read the agent's trail, approve actions (tickets 23 to 25).

- The project exists to learn idiomatic .NET and Azure for a backend role. The front end is there to show the backend working, and the tickets were written with React in mind.
- The APIs are ASP.NET Core minimal APIs and can describe themselves with OpenAPI.
- Live updates come from SignalR, which has an official JavaScript client.
- Aspire can start a Node application next to the .NET projects and hand it the addresses of the services (package `Aspire.Hosting.JavaScript`).
- Node 20 is installed on the developer machine.

## Decision

We will build the web app as a single-page application with React and TypeScript, served in development by Vite and started by the Aspire host. Its API clients are generated from the OpenAPI descriptions of the Analyst API and the Ingestion API, and its tests run in Vitest with React Testing Library.

## Alternatives

### Blazor (WebAssembly or Server)

- **For**: one language and one toolchain; SignalR is built in for Blazor Server; shared types instead of a generated client.
- **Against**: most teams that run .NET backends pair them with a JavaScript front end, and the generated client from OpenAPI is the more useful thing to practise. Blazor Server would hold a connection per user in the API's process.

### Server-rendered pages (Razor Pages with a little JavaScript)

- **For**: least tooling.
- **Against**: a list that changes live and a countdown are client-side behaviour; they would end up as hand-written JavaScript without types or tests.

## Consequences

- **Easier**: the API contract is visible and checked: a change to an endpoint changes the generated types and breaks the build of the app.
- **Harder**: a second toolchain (Node, npm) with its own dependencies and tests. `dotnet test` does not run the app's tests; they run with `npm test` in `src/Sentra.Web`.
- **Follow-up**:
  - In development the browser talks only to the Vite server, which forwards `/api/analyst` and `/api/ingestion` to the services; the APIs need no CORS setting.
  - The OpenAPI documents are checked in under `src/Sentra.Web/openapi` and a test of each API fails when its copy is out of date. The types are generated from them before the dev server, the build and the tests run, so the app builds without the services running.
  - A checkout must sit in a folder without `#` in its path: Vite does not serve or test from one (verified, see below).
  - How the built app is served in Azure is decided with deployment (ticket 30).

## Assumptions to verify

- Verified: `Aspire.Hosting.JavaScript` 17 starts the Vite app and hands it the API addresses as `INGESTION_HTTP` and `ANALYST_HTTP`; the AppHost test for ticket 23 asks the app for its page and for both APIs through it. Not verified: installing the packages on a first run, since they were already installed.
- Verified: under a path with `#` (this repository's folder `event-driven-c#`) the Vite dev server serves scripts untransformed, so the page stays empty, and Vitest finds no test file. A copy of the app outside that folder runs and passes its tests.
- TypeScript stays on version 5: `openapi-typescript` 7 does not run on TypeScript 7. jsdom stays on 26: version 27 needs Node 20.19 or newer.
