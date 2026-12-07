# 0023. Read consumer lag from Kafka in the Grafana stack's collector

- **Status**: Proposed
- **Date**: 2026-12-07
- **Related**: [0001](0001-use-kafka-for-module-events.md), [0008](0008-export-telemetry-with-opentelemetry.md); [Grafana stack design](../design/grafana-stack.html)

## Context

Ticket 27 asks for a pipeline dashboard (throughput, consumer lag, triage duration) and an alert that fires when a worker falls behind, in the local Grafana stack that 0008 chose: one `grafana/otel-lgtm` container.

- The hosts already export OpenTelemetry to the Aspire dashboard through `OTEL_EXPORTER_OTLP_ENDPOINT`, which Aspire sets.
- Consumer lag is the broker's knowledge: the end of each partition against the offset a consumer group committed. No host measures it today.
- A worker that has stopped measures nothing. The alert has to fire exactly then.
- The `grafana/otel-lgtm` 0.42.0 image runs `otelcol-contrib`, which includes the `kafka_metrics` receiver, and accepts extra collector config files as `--otelcol-config=...` container arguments. Verified by reading the image.
- Wolverine reports messages sent, received and handled on a meter named after the service; nothing reports triage duration.

## Decision

We will read consumer lag from Kafka with the `kafka_metrics` receiver in the Grafana container's collector, added by a config file in the repository, and alert on it in Grafana. The hosts send their telemetry to Grafana with a second OTLP exporter beside the Aspire one, and the Incidents module measures triage duration with a histogram of its own.

## Alternatives

### A lag gauge in each host

- **For**: no collector config; the same code works on Container Apps and Kubernetes.
- **Against**: a stopped worker reports no lag, which is the case the alert is for. Measuring other groups' lag from a running host puts operations work into a business host.

### A separate exporter container (kafka-exporter) scraped by Prometheus

- **For**: the well-known tool for consumer lag.
- **Against**: a second container, and a Prometheus scrape config to override inside the lgtm image, which 0008 chose to avoid.

### Hosts export only to the Grafana collector, which forwards to the Aspire dashboard

- **For**: one exporter per host.
- **Against**: the Aspire dashboard's OTLP endpoint needs an API key and runs on the host machine, which the container would have to reach; Aspire sets both up for the hosts already.

## Consequences

- **Easier**: the alert fires while a worker is down, and the dashboard and the rule are files under `observability/` that Grafana loads at start.
- **Harder**: the collector reports lag only for partitions on which the group has committed an offset. A fresh group's partitions that it never read do not count until it reads them once. In a running system every partition has a commit within minutes; right after a new deployment the lag reads low.
- **Harder**: the setup depends on the layout of one image version, so the tag is pinned (0.42.0); an upgrade rechecks the mounts and the receiver's name.
- **Must hold elsewhere**: Sentra's own measurements carry the tenant as a `tenant_id` label, as 0008 asks; the triage duration does. Fine at a handful of tenants; many tenants multiply the series.
- **Follow-up**: in Azure (ticket 30) Application Insights does not read Kafka lag; Event Hubs' own metrics or Azure Monitor take that job there.

## Assumptions to verify

- Lag is per consumer group, summed over partitions; Wolverine's metric names carry the unit (`wolverine_messages_succeeded_Messages_total`). Both checked against Prometheus in the tests of ticket 27; a Wolverine or collector upgrade can rename them.
