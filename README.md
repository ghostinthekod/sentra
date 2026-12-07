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

1. Choose how triage decides. The Pipeline Worker is set to Claude, and won't start until you either give it a key or pick another option. Each command stores the setting in your user secrets, not in the repository:

   - **Claude:** a hosted model, paid per call; incidents are sent to Anthropic.

     ```powershell
     dotnet user-secrets set "Incidents:Triage:Claude:ApiKey" "<your key>" --project src/Incidents/Sentra.Incidents.Host
     ```

   - **Ollama:** a model on your machine, free, and nothing leaves it. Install [Ollama](https://ollama.com), pull the model (a large download), then switch the provider:

     ```powershell
     ollama pull gpt-oss:latest
     ```

     ```powershell
     dotnet user-secrets set "Incidents:Triage:Model:Provider" "Ollama" --project src/Incidents/Sentra.Incidents.Host
     ```

   - **Rules:** no model at all. Fixed rules decide, which is enough to try the rest of the pipeline:

     ```powershell
     dotnet user-secrets set "Incidents:Triage:Engine" "Rules" --project src/Incidents/Sentra.Incidents.Host
     ```

2. Start everything:

   ```powershell
   dotnet run --project src/Sentra.AppHost
   ```

   The AppHost starts PostgreSQL, Kafka and the Grafana stack in containers, then the five hosts and the web app. Open the Aspire dashboard link it prints. When everything shows Running, open the address of `web`.

3. In the web app, send a test scenario, such as `phishing`, and watch its incidents being grouped, triaged and decided.

A local run has no sign-in. Signing analysts in with Entra ID is optional; see the user guide's chapter on tenants and sign-in.

## Configuration

Every setting below can be given in a host's `appsettings.json`, its user secrets, or an environment variable. In an environment variable, `__` (two underscores) takes the place of `:`, so `Incidents:Triage:Claude:ApiKey` becomes `Incidents__Triage__Claude__ApiKey`.

Secrets go in user secrets on your machine and in environment variables or a secret store when deployed, never in a file in the repository. `key.*.txt` and `.env` files are git-ignored.

### How triage decides

A local run needs one of these three on the Pipeline Worker (`src/Incidents/Sentra.Incidents.Host`). Nothing else is needed: the AppHost gives every host its database and Kafka connection strings, and turns sign-in off.

| Choice | Setting | What it needs |
|---|---|---|
| Claude, as the worker's `appsettings.json` is set | `Incidents__Triage__Claude__ApiKey` | **Secret.** An Anthropic API key; each call is paid for, and incidents are sent to Anthropic. Without it the worker refuses to start. |
| Ollama | `Incidents__Triage__Model__Provider=Ollama` | Ollama running, with the model pulled. No key, no cost, and nothing leaves the machine. |
| Rules | `Incidents__Triage__Engine=Rules` | Nothing. Fixed rules decide, and no model is called. |

### Optional

| Setting | Host | Default | What it does |
|---|---|---|---|
| `Incidents__Triage__Claude__Model` | Pipeline Worker | `claude-haiku-5-5` | The Claude model the agent asks. |
| `Incidents__Triage__Ollama__Endpoint` | Pipeline Worker | `http://localhost:11434` | Where Ollama runs, with the scheme. |
| `Incidents__Triage__Ollama__Model` | Pipeline Worker | `gpt-oss:latest` | The Ollama model the agent asks. |
| `Response__Execution__DisableUser`, `Response__Execution__IsolateDevice` | Response Worker | `Simulated` | `Graph` carries the action out through Microsoft Graph; `Simulated` only records it. |
| `Response__Graph__Tenant`, `Response__Graph__AllowedUsers__0`, ... | Response Worker | none | With `Graph`: the one Sentra tenant whose directory it is, and the only users it may disable. |
| `Response__Graph__DirectoryId`, `Response__Graph__ClientId` | Response Worker | none | With `Graph`: the Entra app registration, or a managed identity's client id. |
| `Response__Graph__ClientSecret` | Response Worker | none | **Secret.** With `Graph`: the app registration's secret. Leave it out to use the managed identity. |
| `SignIn__Authority`, `SignIn__Audience`, `SignIn__WebClientId`, `SignIn__Scope` | AppHost | none | Sign analysts in with Entra ID. Without an authority, the APIs and the web app run without sign-in. |

### Running a host on its own

Without the AppHost, a host needs what the AppHost would give it:

| Setting | What it is |
|---|---|
| `ConnectionStrings__sentra` | **Secret.** The PostgreSQL connection string, with its password. |
| `ConnectionStrings__kafka` | The Kafka bootstrap servers, such as `localhost:9092`. |
| `Authentication__Enabled=false`, or `Authentication__Authority` and `Authentication__Audience` | API hosts: sign-in off, or the Entra issuer and the API's app registration. Sign-in is on unless turned off, so an API with neither refuses to start. |

### Tests and tools

| Setting | What it does |
|---|---|
| `SENTRA_UPDATE_OPENAPI=1` | The tests write the OpenAPI snapshots in `src/Sentra.Web/openapi/` anew after an endpoint changed. |
| `Incidents__Triage__Claude__ApiKey` for `Sentra.Incidents.Evaluation` | The triage evaluation reads the key from its own user secrets or from this environment variable. |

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
