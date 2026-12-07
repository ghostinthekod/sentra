<#
.SYNOPSIS
Removes everything up.ps1 deployed for Sentra (ADR 0028): the release, its namespace, and with it the database and Kafka
volumes.

.DESCRIPTION
KEDA and the NGINX ingress controller are left in place unless -RemovePrerequisites is given: other workloads in the
cluster may use them. The images stay in Docker's image store.
#>
[CmdletBinding()]
param(
    [string] $Namespace = 'sentra',
    [string] $Context = 'docker-desktop',
    [switch] $RemovePrerequisites
)

$ErrorActionPreference = 'Stop'

$current = kubectl config current-context
if ($current -ne $Context) {
    throw "kubectl points at '$current', not '$Context'. Switch with: kubectl config use-context $Context"
}

function Invoke-Native([string] $Description, [scriptblock] $Command) {
    Write-Host "==> $Description"
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$Description failed with exit code $LASTEXITCODE." }
}

Invoke-Native 'Uninstalling Sentra' { helm uninstall sentra --namespace $Namespace --wait --ignore-not-found }

# The StatefulSets' volume claims outlive the release; the namespace takes them with it.
Invoke-Native "Deleting namespace $Namespace" { kubectl delete namespace $Namespace --ignore-not-found --wait=true }

if ($RemovePrerequisites) {
    Invoke-Native 'Uninstalling KEDA' { helm uninstall keda --namespace keda --ignore-not-found }
    Invoke-Native 'Uninstalling the NGINX ingress controller' { helm uninstall ingress-nginx --namespace ingress-nginx --ignore-not-found }
    Invoke-Native 'Deleting their namespaces' { kubectl delete namespace keda ingress-nginx --ignore-not-found }
}
