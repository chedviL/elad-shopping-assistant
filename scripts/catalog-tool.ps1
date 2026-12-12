<#
.SYNOPSIS
  Runs the catalog tool (backend/Shopping.CatalogTool) in the .NET SDK Linux container.

.DESCRIPTION
  - Build first:  ./scripts/dotnet.ps1 build Shopping.slnx   (the tool runs the built catalog-tool.dll).
  - catalog-data/ is mounted READ-ONLY at /data; reports are written to .logs/catalog-tool/ (mounted at /reports).
  - With -Database, the container joins the compose network and gets CATALOG_DB_CONNECTION built from .env.
    The value is passed by name (docker -e NAME), so it never appears on a command line or in a log.
    The same name is appended as --target-database: the tool refuses to run if they differ.
  - Run it through scripts/run-guarded.ps1 (timeout + memory floor), one run at a time.

.EXAMPLE
  ./scripts/catalog-tool.ps1 validate --registry /data/registry/contract-2.1 --release /data/releases/r2.1 --report /reports/validate-r2.1.json
  ./scripts/catalog-tool.ps1 -Database shopping_demo migrate
  ./scripts/catalog-tool.ps1 -Database shopping_demo import --registry /data/registry/contract-2.1 --release /data/releases/r2.1 --dry-run --allow-pending-images
#>
# PositionalBinding off: the first tool argument (e.g. "validate") must never bind to -Database.
[CmdletBinding(PositionalBinding = $false)]
param(
    [string] $Database,
    [Parameter(ValueFromRemainingArguments = $true)] [string[]] $ToolArgs
)

$ErrorActionPreference = 'Continue' # docker writes progress to stderr
$repo = Split-Path -Parent $PSScriptRoot
$image = 'mcr.microsoft.com/dotnet/sdk:10.0.405'
$dll = '/artifacts/bin/Shopping.CatalogTool/debug/catalog-tool.dll'
$reports = Join-Path $repo '.logs\catalog-tool'
New-Item -ItemType Directory -Force $reports | Out-Null

$dockerArgs = @(
    'run', '--rm', '--memory', '1g', '--memory-swap', '1g', '--label', 'elad-shopping.dev=1',
    '-v', "${repo}\catalog-data:/data:ro",
    '-v', "${reports}:/reports",
    '-v', 'elad-shopping-dotnet-artifacts:/artifacts:ro',
    '-e', 'DOTNET_CLI_TELEMETRY_OPTOUT=1', '-e', 'DOTNET_NOLOGO=1', '-e', 'DOTNET_gcServer=0', '-e', 'DOTNET_GCConserveMemory=5'
)
# Under scripts/run-guarded.ps1: the guard's per-run label, so an aborted run stops exactly this container.
if ($env:ELAD_GUARD_RUN) { $dockerArgs += @('--label', "elad-shopping.run=$($env:ELAD_GUARD_RUN)") }

if ($Database) {
    if ($Database -notmatch '^[a-z_][a-z0-9_]*$') { Write-Error "Invalid database name '$Database'."; exit 2 }
    $envFile = Join-Path $repo '.env'
    if (-not (Test-Path $envFile)) { Write-Error '.env not found (create it with scripts/init-env.ps1).'; exit 2 }
    $vars = @{}
    foreach ($line in Get-Content $envFile) {
        if ($line -match '^\s*([A-Z0-9_]+)\s*=\s*(.*)$') { $vars[$Matches[1]] = $Matches[2].Trim() }
    }
    foreach ($name in 'POSTGRES_USER', 'POSTGRES_PASSWORD') {
        if (-not $vars[$name]) { Write-Error "$name is missing in .env."; exit 2 }
    }
    $network = 'elad-shopping_default'
    docker network inspect $network *> $null
    if ($LASTEXITCODE -ne 0) { Write-Error "Docker network $network not found: start PostgreSQL with 'docker compose up -d postgres'."; exit 2 }
    # Passed by name only: docker reads the value from this process environment.
    $env:CATALOG_DB_CONNECTION = "Host=postgres;Port=5432;Database=$Database;Username=$($vars['POSTGRES_USER']);Password=$($vars['POSTGRES_PASSWORD'])"
    $dockerArgs += @('--network', $network, '-e', 'CATALOG_DB_CONNECTION')
    $ToolArgs += @('--target-database', $Database)
}

try {
    & docker @dockerArgs -w /data $image dotnet $dll @ToolArgs
    $code = $LASTEXITCODE
}
finally {
    Remove-Item Env:\CATALOG_DB_CONNECTION -ErrorAction SilentlyContinue
}
exit $code
