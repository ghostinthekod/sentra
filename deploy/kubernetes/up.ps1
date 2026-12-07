<#
.SYNOPSIS
Builds Sentra's host images and deploys them with PostgreSQL and Kafka to Docker Desktop's Kubernetes (ADR 0028).

.DESCRIPTION
Run from anywhere: paths are taken from this script's folder. Sentra goes into a namespace of its own; down.ps1
removes it. KEDA and the NGINX ingress controller are cluster-wide, so they are installed only with
-InstallPrerequisites; without them the workers keep one replica and the APIs are reached with kubectl port-forward.

.EXAMPLE
./deploy/kubernetes/up.ps1
./deploy/kubernetes/up.ps1 -InstallPrerequisites
#>
[CmdletBinding()]
param(
    [string] $Namespace = 'sentra',
    [string] $Context = 'docker-desktop',
    [switch] $InstallPrerequisites
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')

# Images built here are seen only by Docker Desktop's own cluster; refuse to deploy them anywhere else.
$current = kubectl config current-context
if ($current -ne $Context) {
    throw "kubectl points at '$current', not '$Context'. Switch with: kubectl config use-context $Context"
}

function Invoke-Native([string] $Description, [scriptblock] $Command) {
    Write-Host "==> $Description"
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$Description failed with exit code $LASTEXITCODE." }
}

if ($InstallPrerequisites) {
    Invoke-Native 'Adding the KEDA chart repository' { helm repo add kedacore https://kedacore.github.io/charts --force-update }
    Invoke-Native 'Adding the ingress-nginx chart repository' { helm repo add ingress-nginx https://kubernetes.github.io/ingress-nginx --force-update }
    Invoke-Native 'Installing KEDA' { helm upgrade --install keda kedacore/keda --namespace keda --create-namespace --wait }
    Invoke-Native 'Installing the NGINX ingress controller' {
        helm upgrade --install ingress-nginx ingress-nginx/ingress-nginx --namespace ingress-nginx --create-namespace --wait
    }
}

# The host's name in the chart, and its project. The .NET SDK builds the image; no Dockerfile.
$hosts = [ordered]@{
    'ingestion'   = 'src/Ingestion/Sentra.Ingestion/Sentra.Ingestion.csproj'
    'pipeline'    = 'src/Incidents/Sentra.Incidents.Host/Sentra.Incidents.Host.csproj'
    'response'    = 'src/Response/Sentra.Response.Host/Sentra.Response.Host.csproj'
    'projections' = 'src/Projections/Sentra.Projections.Host/Sentra.Projections.Host.csproj'
    'analyst'     = 'src/Analyst/Sentra.Analyst.Host/Sentra.Analyst.Host.csproj'
}

foreach ($name in $hosts.Keys) {
    $project = Join-Path $root $hosts[$name]
    Invoke-Native "Building the image sentra-${name}:dev" {
        dotnet publish $project -c Release -t:PublishContainer -p:ContainerRepository="sentra-$name" -p:ContainerImageTag=dev --nologo -v:q
    }
}

Invoke-Native "Deploying Sentra to namespace $Namespace" {
    helm upgrade --install sentra (Join-Path $root 'deploy/helm/sentra') --namespace $Namespace --create-namespace --wait --timeout 10m
}

Write-Host ''
Write-Host "Sentra runs in namespace $Namespace. Reach the Ingestion API with:"
Write-Host "  kubectl port-forward --namespace $Namespace service/sentra-ingestion 8080:80"
if ($InstallPrerequisites) {
    Write-Host 'or through the ingress at http://ingestion.sentra.localhost and http://analyst.sentra.localhost'
}
