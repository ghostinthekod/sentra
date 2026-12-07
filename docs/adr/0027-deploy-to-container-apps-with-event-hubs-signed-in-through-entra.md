# 0027. Deploy to Container Apps from the AppHost, with Event Hubs signed in to through Entra ID

- **Status**: Proposed
- **Date**: 2026-12-07
- **Amends**: [0006](0006-host-on-azure-container-apps.md) on two points, below
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0003](0003-use-postgresql-with-ef-core.md), [0008](0008-export-telemetry-with-opentelemetry.md), [0026](0026-each-worker-serves-its-own-dead-letters-from-a-shared-host-project.md); [Azure deployment design](../design/azure-deployment.html)

## Context

Ticket 30: one command deploys Sentra to Azure Container Apps (0006), with Event Hubs as the Kafka endpoint and Application Insights for telemetry, and the hosts use the Event Hubs endpoint without code changes between a local run and Azure.

- Aspire 17 has hosting packages for Container Apps, Event Hubs, PostgreSQL flexible server, Application Insights and Key Vault (17.0.1, verified on NuGet). `azd up` reads the AppHost's app model when run in publish mode.
- Event Hubs speaks Kafka on `<namespace>.servicebus.windows.net:9093`, Standard tier or above, with `SASL_SSL` and either `PLAIN` with the namespace's connection string or `OAUTHBEARER` with an Entra ID token. Microsoft's own guidance moves Kafka clients to OAuth.
- Aspire's Event Hubs resource gives its host name as an output and grants a managed identity data roles on it; it disables shared-key sign-in by default. 0006 asks that services sign in with managed identity.
- Every module sets up Kafka in its own Infrastructure (`UseKafka(bootstrap)`). Wolverine 6.67 lets a host add to that afterwards (`ConfigureKafka`, with hooks on the producer, consumer and admin client builders).
- The hosts connect to PostgreSQL with a plain Npgsql connection string; Aspire's Azure PostgreSQL defaults to Entra sign-in, which needs a token per connection.
- The project provisions nothing paid without the user, and `azd` is not installed on the development machine.

## Decision

We will describe the Azure deployment in the AppHost, used only in publish mode: a Container Apps environment, Event Hubs (Standard) as the Kafka endpoint, PostgreSQL flexible server with password sign-in, and Application Insights; `azd up` provisions and deploys it and `azd down --purge` removes it. The hosts sign in to Event Hubs as their managed identity with `OAUTHBEARER`, switched on by configuration (`Kafka:SignIn=EntraId`) through a shared host project, `Sentra.KafkaSignIn`, that each host applies after its module's messaging setup; a local run stays on the plain Kafka container.

This amends 0006 on two points. PostgreSQL is signed in to with a password, not a managed identity; Entra sign-in for the database is a follow-up. Workers are not yet scaled on consumer lag; Container Apps applies its default HTTP scale rule to every app with an endpoint, and lag-based scaling is a follow-up. The Kubernetes path (ticket 31) scales on lag with KEDA.

## Alternatives

### `SASL PLAIN` with the namespace connection string

- **For**: only configuration (four librdkafka settings), no token code.
- **Against**: a long-lived key to keep in Key Vault, with local auth switched back on; getting the key into the deployment in the same `azd up` needs hand-written Bicep. Microsoft is moving Kafka clients away from it.

### Entra sign-in in each module's messaging setup

- **For**: the module sets up its whole Kafka connection in one place.
- **Against**: five copies of the same token code, and every Infrastructure project would reference Azure.Identity for a hosting concern. A host project keeps it beside the other host plumbing (0026).

### Azure PostgreSQL with Entra sign-in

- **For**: no password at all.
- **Against**: Npgsql then needs a token callback in every module's `DbContext` setup. Password sign-in, with the password a secret parameter that Aspire keeps in Key Vault, needs no code; Entra can follow.

### Hand-written Bicep instead of the app model

- **For**: every resource setting in view.
- **Against**: a second description of the same system that drifts from the AppHost; 0006 chose the app model.

## Consequences

- **Easier**: the local AppHost and the Azure deployment are one description; no Kafka key exists anywhere.
- **Harder**: the Kafka sign-in in Azure is untested until a subscription is used. Tests prove that a host configured for it asks for `SASL_SSL` with `OAUTHBEARER` (the Pipeline Worker is built; the other hosts are held to the shared setup by an architecture test), that the producer, consumer and admin clients each ask the credential for a token with the namespace's scope, and that a refused credential is reported to the client. They do not prove that Event Hubs accepts the token, nor which managed identity `AZURE_CLIENT_ID` selects.
- **Must hold elsewhere**: topics are created through Kafka's admin protocol (`AutoProvision`), so the hosts' identity needs the Event Hubs Data Owner role, not only sender and receiver. The Grafana stack and the web app's dev server stay local; the web app's deployment is a follow-up.

## Assumptions to verify

- Event Hubs accepts a Container Apps managed identity's token over Kafka `OAUTHBEARER` with the scope `https://<namespace>.servicebus.windows.net/.default`, and creates topics through the admin protocol for a Data Owner. From Microsoft's Event Hubs for Kafka documentation; check with the first `azd up`.
- Container Apps can scale the workers on Kafka consumer lag against Event Hubs (0006's open assumption): not attempted in this ticket.
- Several replicas starting together race on the migrations a host applies at startup (ADR 0003). Ticket 31 found it real and fixed it: EF Core's own migration lock did not keep replicas apart on PostgreSQL: eight Pipeline Worker replicas starting together on an empty database failed with a duplicate migration history row or a table that already existed. Every host now migrates under a PostgreSQL advisory lock (`MigrateOneAtATimeAsync` in ServiceDefaults); the same test then passed in every run.
- `AddAzureContainerAppEnvironment` deploys Aspire's dashboard by default; whether the hosts then also export to it over OTLP was not checked.
