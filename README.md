# Sentra

A multi-tenant security alert pipeline, built as a learning project for idiomatic .NET, event-driven design and Azure.

Sentra takes security alerts from customer organisations (tenants) and groups the alerts about one user or device into an incident. An LLM agent then triages the incident and gives it a verdict. A benign incident is closed without a person. A suspicious one goes to an analyst. A malicious one asks for a response action, such as disabling a user, which the tenant's guardrail policy approves, blocks or holds for an analyst to decide. Every step of a response action is kept in an audit log.

![The incident list in Sentra's web app](docs/user-guide/images/03-list-triaged.jpg)

> **Status:** a learning project, not a product. It runs on a developer machine with test tenants and simulated alerts. An approved response action is recorded by a simulated executor unless Microsoft Graph is configured.

## How it works

```
alert ─▶ Ingestion API ─▶ Kafka ─▶ Pipeline Worker ─▶ verdict
                                    (groups, triages)    ├─ benign      → auto-resolved
                                                          ├─ suspicious  → escalation   ─▶ Analyst API ─▶ web app
                                                          └─ malicious   → response action ─▶ Response Worker
                                                                                              (guardrails, approval,
                                                                                               executor, audit log)
```

- **Grouping**: alerts about the same entity in one tenant, inside a time window, become one incident.
- **Triage**: an agent built on Microsoft Agent Framework asks the model for a typed verdict: benign, suspicious or malicious, with a confidence and its reasons. It may look up the user's recent sign-ins and the entity's past incidents, within a fixed number of lookups. If the model fails or times out, fixed rules decide instead. A verdict below 70% confidence becomes suspicious.
- **Response**: each tenant's guardrail policy approves, blocks or holds an action. A held action waits for an analyst until its approval deadline, then expires. An approved action is carried out once, retried on failure, and audited.
- **Live views**: the React web app shows the incident list, the incident detail with the agent's trail, and the approvals screen with a countdown. All three update over SignalR.

## Architecture

A modular monolith: one solution, one PostgreSQL database with a schema per module, and five hosts that talk only through messages on Kafka.

| Host | Module | Job |
|---|---|---|
| Ingestion API | Ingestion | Accepts alerts, drops duplicates, announces `AlertReceived` |
| Pipeline Worker | Incidents | Groups alerts into incidents, triages them, announces the outcome |
| Analyst API | Analyst | Escalations, held actions, the incident list and detail, live updates for the web app |
| Response Worker | Response | Guardrail policy, approval, expiry, execution and the audit log |
| Projection Worker | Projections | Per-tenant metrics, read through the Analyst API |

The modules with domain logic follow clean architecture with DDD tactical patterns: Domain, Application, Infrastructure and Host projects, with dependencies pointing inward. Architecture tests enforce the rules. Decisions and their reasons are recorded in [`docs/adr/`](docs/adr).

**Stack:** .NET 10, ASP.NET Core minimal APIs, Wolverine with Kafka (transactional outbox and inbox, retries, dead letters), EF Core with PostgreSQL, Microsoft Agent Framework with Claude Haiku or Ollama, .NET Aspire, OpenTelemetry with the Aspire dashboard and a Grafana stack (Tempo, Loki, Prometheus), React with Vite and TypeScript, xUnit with Testcontainers. Deployment targets are Azure Container Apps with Event Hubs and Application Insights, and a local Kubernetes cluster from a Helm chart.

## Getting started

You need the .NET 10 SDK, Node.js and Docker Desktop.

1. Give the triage agent a Claude API key. The key stays in your user secrets and never in the repository:

   ```powershell
   dotnet user-secrets set "Incidents:Triage:Claude:ApiKey" "<your key>" --project src/Incidents/Sentra.Incidents.Host
   ```

   To use a local model instead, set `Incidents:Triage:Model:Provider` to `Ollama` in the Pipeline Worker's settings.

2. Start everything:

   ```powershell
   dotnet run --project src/Sentra.AppHost
   ```

   The AppHost starts PostgreSQL, Kafka and the Grafana stack in containers, then the five hosts and the web app. Open the Aspire dashboard link it prints. When everything shows Running, open the address of `web`.

3. In the web app, send a test scenario, such as `phishing`, and watch its incidents being grouped, triaged and decided.

A local run has no sign-in. Signing analysts in with Entra ID is optional; see the user guide's chapter on tenants and sign-in.

## Tests

```powershell
dotnet test Sentra.slnx
```

The domain tests use plain objects. The application and infrastructure tests run against real PostgreSQL and Kafka through Testcontainers, so Docker must be running. The web app has its own tests (`npm test` in `src/Sentra.Web`).

## Documentation

The documentation is published on GitHub Pages: **https://ghostinthekod.github.io/sentra/**

- **[User guide](https://ghostinthekod.github.io/sentra/user-guide/)**: how to use Sentra, with screenshots.
- **[Developer tutorial](https://ghostinthekod.github.io/sentra/tutorial/)**: a walk through the code.
- **[Design documents](https://ghostinthekod.github.io/sentra/design/)**: how each module works and why, with clickable diagrams.
- **Architecture decisions**: [`docs/adr/`](docs/adr).

The site is the `docs/` folder of `main`, served as it is. The HTML pages are built from `src/` folders beside them: rebuild with `node tools/build-design-docs.mjs` and `node docs/tutorial/build.mjs [docs/user-guide]`, then commit the output. To read the docs locally, run `node tools/serve-docs.mjs` and open http://localhost:4173/.

## Repository layout

```
src/            the hosts, modules, contracts, AppHost, simulator and web app
tests/          unit, integration, architecture, end-to-end and deployment tests
docs/           ADRs, design documents, tutorial and user guide
deploy/         Helm chart and scripts for local Kubernetes
observability/  Grafana dashboards, alert rules and collector settings
spikes/         throwaway experiments that settled early decisions
```

## License

[MIT](LICENSE)
