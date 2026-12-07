# 0028. Run on local Kubernetes from a hand-written Helm chart

- **Status**: Proposed
- **Date**: 2026-12-07
- **Related**: [0006](0006-host-on-azure-container-apps.md), [0027](0027-deploy-to-container-apps-with-event-hubs-signed-in-through-entra.md), [0001](0001-use-kafka-for-module-events.md), [0003](0003-use-postgresql-with-ef-core.md); [Kubernetes deployment design](../design/kubernetes-deployment.html)

## Context

Ticket 31: one command deploys Sentra to a Kubernetes cluster on the developer's machine, with health probes, configuration from ConfigMaps and secrets from Secrets, the Pipeline and Response Workers scaling on Kafka consumer lag (KEDA), and the two APIs behind an ingress. The manifests should move to AKS with only the Azure-specific parts changed. Container Apps stays the Azure target (0006, 0027).

- The development machine has Docker Desktop with its Kubernetes cluster running (1.36, Docker runtime, so images built locally need no registry), `kubectl` and `helm` 4. It has no `kind`, `k3d` or `aspire` CLI. The cluster already runs other, unrelated workloads.
- Aspire.Hosting.Kubernetes 17.0.1 is stable (verified on NuGet). Its API models Deployments, Services, ConfigMaps, Secrets, an ingress resource, probe and autoscaler types, and extra resources per service (verified in the package's API documentation). It has no KEDA type. It publishes through the `aspire` CLI, and a second compute environment beside Azure in the same AppHost means choosing one per resource.
- The .NET SDK builds container images from a project without a Dockerfile (`dotnet publish -t:PublishContainer`).
- Every host applies its module's migrations at startup (0003). EF Core's own migration lock did not keep replicas apart on PostgreSQL: eight Pipeline Worker replicas starting together on an empty database failed with a duplicate migration history row or a table that already existed. Every host now migrates under a PostgreSQL advisory lock (`MigrateOneAtATimeAsync` in ServiceDefaults); the same test then passed in every run. (`StartupMigrationTests`)
- Messages about one entity share a partition key (0001), and topics have 12 partitions, so a consumer group can grow to 12 replicas with order per entity kept.

## Decision

We will describe the Kubernetes deployment in a hand-written Helm chart (`deploy/helm/sentra`), deployed by a script (`deploy/kubernetes/up.ps1`, removed by `down.ps1`) to Docker Desktop's Kubernetes in a namespace of its own, with images built by the .NET SDK. PostgreSQL and Kafka run in the chart for a local cluster only, switched off by values where managed services take over. KEDA and an NGINX ingress controller are cluster-wide prerequisites the script installs only when asked (`-InstallPrerequisites`); the chart renders its KEDA objects only when the cluster knows KEDA's API.

## Alternatives

### Generate the manifests from the AppHost with Aspire.Hosting.Kubernetes

- **For**: one description of the system for local runs, Azure and Kubernetes; ingress, ConfigMaps and Secrets come from the app model.
- **Against**: KEDA's `ScaledObject` is not modelled and would be a hand-made resource type inside generated YAML; publishing needs the `aspire` CLI; two compute environments in one AppHost make every resource choose one. The generated chart is also harder to read as a lesson in Kubernetes objects. Worth revisiting when KEDA is modelled.

### Plain manifests applied with `kubectl`

- **For**: nothing between the reader and the objects.
- **Against**: no values per environment (local versus AKS), no generated password kept across upgrades, and no single uninstall.

### kind or k3d instead of Docker Desktop's cluster

- **For**: a throwaway cluster per run, nothing shared with other work.
- **Against**: not installed; images must be loaded into the cluster. Docker Desktop's cluster is already running and sees locally built images. A namespace of its own keeps Sentra apart.

## Consequences

- **Easier**: every Kubernetes object is in view; `helm uninstall` and deleting the namespace remove everything Sentra created.
- **Harder**: a third description of the hosts beside the AppHost's two modes; a new host or setting is added in both. The chart's tests (`Sentra.Tests.Deployment`) render it and check probes, secrets and scaling, so drift in what matters shows.
- **Follow-up**: KEDA and the ingress controller are installed once per cluster, outside the chart. Each host serves `/health/live` and `/health/ready` (the Projection Worker got an HTTP port for this). The triage engine is the rules in the cluster: no model is reachable from it.

## Assumptions to verify

- KEDA's Kafka scaler reads the lag of the `sentra-pipeline` and `sentra-response` groups and scales the Deployments between one and the partition count. Checked only by rendering the chart unless KEDA is installed.
- The NGINX ingress controller on Docker Desktop answers on `localhost`, and `*.sentra.localhost` resolves to it. Checked only by rendering unless the controller is installed.
