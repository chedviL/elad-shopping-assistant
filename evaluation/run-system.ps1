<#
.SYNOPSIS
  Executes a prepared evaluation run against the real system (G1/G2 structured search tools, R2.2 in Testcontainers).

.DESCRIPTION
  Builds the backend and runs only the EvaluationExecutor (backend/Shopping.Tests.Integration/Evaluation) through the
  project's guards: scripts/run-guarded.ps1 (hard timeout, process-tree kill, free-RAM floor) and scripts/dotnet.ps1
  (Linux SDK container). Isolation from a parallel development session:
    - own build-output volume  (elad-shopping-eval-dotnet-artifacts), never the shared one;
    - own SDK container label  (elad-shopping.eval=1); the guard only ever cleans up that label;
    - a throwaway Testcontainers database; shopping_demo / shopping_images are never touched;
    - the catalog folder is mounted read-only.
  Normally called by `python -m evalrunner run ...`; can be run by hand on a folder made by `python -m evalrunner prepare`.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File evaluation/run-system.ps1 -RunDir evaluation/runs/<run-id>/io
#>
param(
    [Parameter(Mandatory = $true)] [string] $RunDir,
    [switch] $SkipBuild,
    [int] $BuildTimeoutSeconds = 900,
    [int] $TestTimeoutSeconds = 2400,
    [int] $MinAvailableMB = 650,   # above the dev session's usual 400: this run yields first under memory pressure
    [int] $StartMinAvailableMB = 900
)

$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent $PSScriptRoot
$guard = Join-Path $repo 'scripts\run-guarded.ps1'
$dotnet = Join-Path $repo 'scripts\dotnet.ps1'
$label = 'elad-shopping.eval=1'

if (-not (Test-Path (Join-Path $RunDir 'requests.json'))) { Write-Host "No requests.json in $RunDir"; exit 2 }

# Pre-flight: never compete with a parallel development session for this machine's memory. Refuse to start while any
# development test container (label elad-shopping.dev=1) or SDK container runs, or when free RAM is below the start floor.
$busy = docker ps --filter 'label=elad-shopping.dev=1' --format '{{.Names}}' 2>$null
if ($busy) { Write-Host "[eval] refusing to start: development test containers are running ($($busy -join ', ')). Try again when they finish."; exit 3 }
$available = (Get-CimInstance Win32_PerfFormattedData_PerfOS_Memory).AvailableMBytes
if ($available -lt $StartMinAvailableMB) { Write-Host "[eval] refusing to start: ${available} MB free < ${StartMinAvailableMB} MB start floor."; exit 3 }

# Catalog releases are local only (git-ignored). A worktree has none: use the main checkout's folder, read-only.
$catalog = @($env:ELAD_CATALOG_DATA_DIR, (Join-Path $repo 'catalog-data'), (Join-Path (Split-Path -Parent $repo) 'elad-shopping-assistant\catalog-data')) |
    Where-Object { $_ -and (Test-Path (Join-Path $_ 'releases\r2.2')) } | Select-Object -First 1
if (-not $catalog) { Write-Host 'catalog-data with releases/r2.2 not found (set ELAD_CATALOG_DATA_DIR).'; exit 2 }
$certs = @((Join-Path $repo 'certs'), (Join-Path (Split-Path -Parent $repo) 'elad-shopping-assistant\certs')) |
    Where-Object { Test-Path (Join-Path $_ '*.crt') } | Select-Object -First 1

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
    $code = Invoke-Guarded 'build Shopping.Tests.Integration/Shopping.Tests.Integration.csproj /m:1 /nodeReuse:false /p:UseSharedCompilation=false' $BuildTimeoutSeconds 'eval-build'
    if ($code -ne 0) { Write-Host "[eval] build failed (exit $code)"; exit $code }
}
$code = Invoke-Guarded 'test --project Shopping.Tests.Integration --no-build --filter-class Shopping.Tests.Integration.Evaluation.EvaluationExecutor' $TestTimeoutSeconds 'eval-exec'
Write-Host "[eval] executor exit $code"
exit $code
