<#
.SYNOPSIS
  Starts the live-evaluation host: the real API (tested commit) over R2.2 + real document vectors, on 127.0.0.1:<Port>.

.DESCRIPTION
  Same isolation and guards as evaluation/run-system.ps1: scripts/run-guarded.ps1 (hard timeout, process-tree kill,
  free-RAM floor 650 MB), the Linux SDK container through scripts/dotnet.ps1, own build volume
  (elad-shopping-eval-dotnet-artifacts), own container label (elad-shopping.eval=1), a throwaway Testcontainers database,
  catalog folder mounted read-only. Runs only EvaluationLiveHost; it writes <RunDir>/ready.json when serving and stops
  when <RunDir>/stop exists (written by the Python harness) or after MaxMinutes.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File evaluation/live/host.ps1 -RunDir evaluation/live-runs/<id>/host
#>
param(
    [Parameter(Mandatory = $true)] [string] $RunDir,
    [int] $Port = 5191,
    [int] $MaxMinutes = 90,
    [switch] $SkipBuild,
    [int] $MinAvailableMB = 650,
    [int] $StartMinAvailableMB = 900
)

$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$guard = Join-Path $repo 'scripts\run-guarded.ps1'
$dotnet = Join-Path $repo 'scripts\dotnet.ps1'
$label = 'elad-shopping.eval=1'

# EVAL_ALLOW_DEV_CONTAINERS: comma-separated container NAMES the owner allowed for this run (e.g. a running preview).
$allowed = @(($env:EVAL_ALLOW_DEV_CONTAINERS -split ',') | Where-Object { $_ })
$busy = docker ps --filter 'label=elad-shopping.dev=1' --format '{{.Names}}' 2>$null | Where-Object { $allowed -notcontains $_ }
if ($busy) { Write-Host "[live-host] refusing to start: development test containers are running ($($busy -join ', '))."; exit 3 }
$available = (Get-CimInstance Win32_PerfFormattedData_PerfOS_Memory).AvailableMBytes
if ($available -lt $StartMinAvailableMB) { Write-Host "[live-host] refusing to start: ${available} MB free < ${StartMinAvailableMB} MB."; exit 3 }

$catalog = @($env:ELAD_CATALOG_DATA_DIR, (Join-Path $repo 'catalog-data'), (Join-Path (Split-Path -Parent $repo) 'elad-shopping-assistant\catalog-data')) |
    Where-Object { $_ -and (Test-Path (Join-Path $_ 'releases\r2.2')) } | Select-Object -First 1
if (-not $catalog) { Write-Host 'catalog-data with releases/r2.2 not found.'; exit 2 }
$certs = @((Join-Path $repo 'certs'), (Join-Path (Split-Path -Parent $repo) 'elad-shopping-assistant\certs')) |
    Where-Object { Test-Path (Join-Path $_ '*.crt') } | Select-Object -First 1

New-Item -ItemType Directory -Force $RunDir | Out-Null
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $RunDir 'ready.json'), (Join-Path $RunDir 'stop')
"{`"maxMinutes`": $MaxMinutes}" | Out-File -Encoding ascii (Join-Path $RunDir 'live-host.json')

$env:ELAD_DOTNET_ARTIFACTS_VOLUME = 'elad-shopping-eval-dotnet-artifacts'
$env:ELAD_DOTNET_CONTAINER_LABEL = $label
$env:ELAD_CATALOG_DATA_DIR = (Resolve-Path $catalog).Path
if ($certs) { $env:ELAD_CERTS_DIR = (Resolve-Path $certs).Path }
$env:ELAD_EVAL_IO_DIR = (Resolve-Path $RunDir).Path

function Invoke-Guarded([string] $arguments, [int] $timeout, [string] $logName) {
    & $guard -FilePath powershell -Arguments "-NoProfile -ExecutionPolicy Bypass -File `"$dotnet`" $arguments" `
        -WorkingDirectory (Join-Path $repo 'backend') -TimeoutSeconds $timeout -MinAvailableMB $MinAvailableMB `
        -LogName $logName -DockerCleanupLabel $label | Out-Host
    return $LASTEXITCODE
}

if (-not $SkipBuild) {
    $code = Invoke-Guarded 'build Shopping.Tests.Integration/Shopping.Tests.Integration.csproj /m:1 /nodeReuse:false /p:UseSharedCompilation=false' 900 'eval-live-build'
    if ($code -ne 0) { Write-Host "[live-host] build failed (exit $code)"; exit $code }
}
$env:ELAD_EVAL_LIVE_PORT = "$Port"
$code = Invoke-Guarded 'test --project Shopping.Tests.Integration --no-build --filter-class Shopping.Tests.Integration.Evaluation.EvaluationLiveHost' (($MaxMinutes + 10) * 60) 'eval-live-host'
Write-Host "[live-host] exit $code"
exit $code
