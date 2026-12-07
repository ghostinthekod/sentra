# 0006. Host on Azure Container Apps

- **Status**: Accepted
- **Date**: 2026-12-04
- **Related**: [0001](0001-use-kafka-for-module-events.md), [whiteboard](https://claude.ai/artifact/6ZJUQRbryvk2ymuEBpgU2u)

## Context

Sentra has four .NET hosts (two APIs, two workers) and a React web app. Workers should scale with their Kafka backlog. Local development runs everything under .NET Aspire. The project has 3-5 weeks of evenings, so time spent on operations is time not spent on .NET and the domain. Running costs should be near zero when idle.

## Decision

We will deploy each host as a container to Azure Container Apps, provisioned from the Aspire app model with `azd up`, scaling workers on consumer lag.

## Alternatives

### Azure Kubernetes Service

- **For**: full Kubernetes; existing Kubernetes knowledge applies; the most common enterprise target.
- **Against**: cluster, ingress, scaling and upgrades to manage; a cluster costs money while idle.

### Azure Functions

- **For**: least infrastructure; pay per execution.
- **Against**: less control over Kafka partition handling and long-running consumers; a different hosting model from the worker hosts.

## Consequences

- **Easier**: one command from local app model to cloud; scale to zero when idle; no cluster to operate.
- **Harder**: the Kubernetes API is hidden, so nothing here demonstrates Kubernetes skills.
- **Follow-up**: hosts stay plain containers with health endpoints, so moving to Kubernetes later needs manifests, not code changes. Secrets come from Key Vault and services authenticate with managed identity.

## Assumptions to verify

- Container Apps can scale on Kafka consumer lag against Event Hubs' Kafka endpoint. Check the available scale rules before the Azure milestone.
- If the target job lists Kubernetes or AKS, reconsider: deploying to AKS as a final step would then be worth its cost.
