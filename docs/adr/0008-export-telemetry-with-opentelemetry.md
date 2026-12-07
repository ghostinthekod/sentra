# 0008. Export telemetry with OpenTelemetry to the Aspire dashboard, Grafana and Application Insights

- **Status**: Accepted
- **Date**: 2026-12-04
- **Related**: [0002](0002-use-wolverine-for-messaging.md), [0004](0004-triage-incidents-with-an-llm-agent.md), [whiteboard](https://claude.ai/artifact/6ZJUQRbryvk2ymuEBpgU2u)

## Context

An alert passes through several hosts and Kafka topics before it becomes a verdict or an executed action. Understanding a failure or a slow path needs one trace across all of them, logs tied to that trace, and metrics per tenant. We want to view traces, logs and metrics locally, keep dashboards between runs, and alert on symptoms such as growing consumer lag. In Azure the natural backend is Application Insights. The code should not depend on any one backend.

## Decision

We will instrument every host with OpenTelemetry only, and export to the Aspire dashboard for day-to-day development, to a local Grafana stack (one `grafana/otel-lgtm` container) for saved dashboards and alert rules, and to Application Insights in Azure, where Azure Monitor provides alerting.

## Alternatives

### Jaeger, Prometheus and Seq as separate tools

- **For**: each is a well-known best-of-breed tool.
- **Against**: three containers and three configurations to wire up for the same result.

### Application Insights SDK directly

- **For**: richest Azure integration.
- **Against**: ties the code to Azure; no local equivalent.

### Aspire dashboard only

- **For**: zero setup.
- **Against**: data is in memory and lost on restart; no saved dashboards; no alerting.

## Consequences

- **Easier**: switching or adding a backend is configuration; local and cloud use the same instrumentation.
- **Harder**: one more local container; dashboards and alert rules exist twice (Grafana locally, Azure Monitor in the cloud).
- **Follow-up**:
  - Trace context travels in Kafka message headers, so one alert is one trace.
  - Spans, logs and metrics carry the tenant identifier.
  - The triage agent's model and tool calls appear as spans, with token counts.
  - Custom metrics: auto-resolution and escalation rate, time from alert to verdict, approval wait and expiry, consumer lag, dead-lettered messages.
  - Alert rules fire on symptoms held for a duration: growing lag, any dead letter, late verdicts, stuck outbox.

## Assumptions to verify

- The `grafana/otel-lgtm` image is current and accepts OTLP from Aspire-hosted services. Verify when adding it to the AppHost.

## Verified

### Trace context across Kafka (2026-12-04, WolverineFx 6.67.0)

Evidence: `ConsumingTests` in `spikes/Sentra.Spikes.Wolverine`.

- **Holds.** A message published inside an activity, through the durable outbox to Kafka, was handled inside an activity with the same trace id.

Not covered: the test compares trace ids in one process with an in-memory listener. Nothing was exported there. The trace across two hosts and the export are covered below; only the Aspire dashboard view remains open.

### One trace across two hosts, and export over OTLP (2026-12-04, OpenTelemetry 1.21.0)

Evidence: `tests/Sentra.Tests.EndToEnd`. The Ingestion API and the Pipeline Worker run in one process against PostgreSQL and Kafka in containers.

- **Holds.** One posted alert gives one trace with, in order: the HTTP POST, Wolverine's send of `AlertReceived`, the receive and the handler in the worker, the send of `IncidentOpened`, the handling of the scheduled `TriageDue`, and the send of `TriageCompleted`. The scheduled message keeps the trace of the alert that caused it.
- **Holds.** A log line written in a handler of either host carries that trace id, and the tenant as the structured value `TenantId`.
- **Holds.** A host built with the shared setup and `OTEL_EXPORTER_OTLP_ENDPOINT` pointing at a local HTTP listener posted to `/v1/traces`, `/v1/logs` and `/v1/metrics`. With the exporter line removed, nothing arrived. Without the variable, no exporter is registered.
- **Control.** With the ASP.NET Core tracing line removed, both trace tests failed (no span for the POST). In a second run three lines were changed together (the Wolverine source removed, the formatted message switched off, the exporter made unconditional) and all four telemetry tests failed; that run does not separate the three.

Not covered: the two hosts as separate processes; the Aspire dashboard view; whether the Aspire host passes the collector address to projects added with `AddDotnetProject`. Of the follow-ups above, only logs carry the tenant so far; spans and metrics do not. Metrics are the runtime's only: ASP.NET Core, HttpClient and Wolverine meters are added when a test asks for them.

### Where the setup lives

The setup is one project, `Sentra.ServiceDefaults`, with one entry point, `AddSentraTelemetry`. It is the second project shared across modules, beside `Sentra.Contracts`, and is kept narrow: only a composition root may reference it (a host, or a thin module that is its own host), it references nothing of Sentra, and it holds host setup only, no domain or message types. `DependencyRuleTests` enforces the first two. `CLAUDE.md` does not state this rule yet.
