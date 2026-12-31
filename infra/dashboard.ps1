<#
.SYNOPSIS
    Runs the Aspire dashboard in Docker to see the traces, metrics and logs of the API.
.DESCRIPTION
    UI on http://localhost:18888 and OTLP/gRPC on port 4317, both reachable only from this machine.
    That is why the login is turned off. Telemetry is kept in memory: it is lost when the container stops.
.EXAMPLE
    ./infra/dashboard.ps1
    ./infra/dashboard.ps1 -Stop
#>
param([switch]$Stop)

$ErrorActionPreference = 'Stop'
$name = 'freight-dashboard'

if ($Stop) {
    docker stop $name
    return
}

docker run --rm -d --name $name `
    -p 127.0.0.1:18888:18888 `
    -p 127.0.0.1:4317:18889 `
    -e ASPIRE_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS=true `
    mcr.microsoft.com/aspire/dashboard:17
if ($LASTEXITCODE -ne 0) { throw "docker run failed (exit code $LASTEXITCODE). Is Docker Desktop running?" }

Write-Host 'Dashboard: http://localhost:18888'
