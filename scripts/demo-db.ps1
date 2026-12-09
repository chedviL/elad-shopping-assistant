<#
.SYNOPSIS
  Creates the separate local demo database (default shopping_demo) in the existing PostgreSQL container,
  ONLY if it does not exist yet. Contract v2.1 §16.1.

.DESCRIPTION
  - Never drops, resets or alters an existing database, and never touches Docker volumes.
  - Refuses the development database name from .env (POSTGRES_DB): that database keeps the dev seed.
  - Uses psql inside the postgres container over its local socket (no password on any command line).
  - Afterwards apply the schema with the catalog tool:  ./scripts/catalog-tool.ps1 -Database shopping_demo migrate
  - The demo database is never seeded with the development catalog (the API seed runs only on POSTGRES_DB, and
    Database:SeedDevelopmentCatalog must stay false for any API pointed at the demo database).

.EXAMPLE
  docker compose up -d postgres
  ./scripts/demo-db.ps1
#>
param([string] $Name = 'shopping_demo')

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if ($Name -notmatch '^[a-z_][a-z0-9_]*$') { throw "Invalid database name '$Name'." }

$vars = @{}
foreach ($line in Get-Content (Join-Path $repo '.env')) {
    if ($line -match '^\s*([A-Z0-9_]+)\s*=\s*(.*)$') { $vars[$Matches[1]] = $Matches[2].Trim() }
}
$user = $vars['POSTGRES_USER']
if (-not $user) { throw 'POSTGRES_USER is missing in .env.' }
if ($Name -eq $vars['POSTGRES_DB']) { throw "Refusing to use the development database '$Name' as the demo database." }

Push-Location $repo
try {
    $ErrorActionPreference = 'Continue'
    $exists = docker compose exec -T postgres psql -U $user -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$Name'"
    if ($LASTEXITCODE -ne 0) { throw 'Could not query PostgreSQL (is it running? docker compose up -d postgres).' }
    if ("$exists".Trim() -eq '1') {
        Write-Host "demo-db: database '$Name' already exists; nothing changed."
    }
    else {
        docker compose exec -T postgres psql -U $user -d postgres -v ON_ERROR_STOP=1 -c "CREATE DATABASE $Name"
        if ($LASTEXITCODE -ne 0) { throw "CREATE DATABASE $Name failed." }
        Write-Host "demo-db: created database '$Name'. Next: ./scripts/catalog-tool.ps1 -Database $Name migrate"
    }
    docker compose exec -T postgres psql -U $user -d postgres -tAc "SELECT datname FROM pg_database WHERE NOT datistemplate ORDER BY datname"
}
finally {
    Pop-Location
}
