<#
.SYNOPSIS
  Runs any `dotnet` command for backend/ inside the official .NET 10 SDK Linux container.

.DESCRIPTION
  Why: on this machine Windows Smart App Control blocks loading locally built (unsigned) DLLs,
  so `dotnet run`, `dotnet test` and `dotnet ef` cannot execute on the host. Linux containers are
  not affected. On machines without that restriction, plain `dotnet ...` in backend/ works the same.

  - Mounts backend/ at /src/backend; Linux build output goes to a Docker volume (not your bin/obj).
  - Mounts the Docker socket so Testcontainers can start PostgreSQL for integration tests.
  - Installs optional extra CAs from certs/ (TLS-inspecting networks).
  - Low-memory profile: no long-lived MSBuild/Roslyn build servers, workstation GC, 2 GB cap.
    For tests on a memory-constrained machine, build first, then `test --no-build`.

.EXAMPLE
  ./scripts/dotnet.ps1 test Shopping.slnx
  ./scripts/dotnet.ps1 tool run dotnet-ef migrations list --project Shopping.Infrastructure --startup-project Shopping.Api
#>
param([Parameter(ValueFromRemainingArguments = $true)] [string[]] $DotnetArgs)

# 'Continue': Windows PowerShell 5.1 would otherwise abort on docker's normal stderr progress output.
$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent $PSScriptRoot
$image = 'mcr.microsoft.com/dotnet/sdk:10.0.405'
# A second checkout (git worktree) working in parallel sets its own volume, so two builds never share bin/obj.
$artifactsVolume = if ($env:ELAD_DOTNET_ARTIFACTS_VOLUME) { $env:ELAD_DOTNET_ARTIFACTS_VOLUME } else { 'elad-shopping-dotnet-artifacts' }
$quotedArgs = ($DotnetArgs | ForEach-Object { "'" + ($_ -replace "'", "'\''") + "'" }) -join ' '

$inner = @"
set -e
cp /certs/*.crt /usr/local/share/ca-certificates/ 2>/dev/null || true
update-ca-certificates >/dev/null 2>&1 || true
dotnet tool restore >/dev/null
dotnet $quotedArgs
"@ -replace "`r", ''

# The local catalog release (git-ignored) is mounted READ-ONLY when present: the R2.2 search integration tests import it
# into their own throwaway Testcontainers database. Nothing is ever written back to catalog-data/.
$catalogMount = @()
if (Test-Path "${repo}\catalog-data") { $catalogMount = @('-v', "${repo}\catalog-data:/src/catalog-data:ro", '-e', 'CATALOG_DATA_DIR=/src/catalog-data', '-e', 'REQUIRE_R22_CATALOG=1') }
# Real Gemini vectors exported by the indexing job (python -m app.indexing index --export / embed-queries): when they exist,
# the G3 real-embedding tests must run (a missing or broken file fails them instead of skipping).
if (Test-Path "${repo}\catalog-data\embeddings\r2.2-documents.gemini-embedding-2.768.task-prefix-v1.json") { $catalogMount += @('-e', 'REQUIRE_R22_EMBEDDINGS=1') }

# Under scripts/run-guarded.ps1 the container also carries the guard's per-run label, so an aborted run stops
# exactly this container (and nothing else).
$runLabel = @()
# The id also goes into the container, so Testcontainers labels the test databases with it.
if ($env:ELAD_GUARD_RUN) { $runLabel = @('--label', "elad-shopping.run=$($env:ELAD_GUARD_RUN)", '-e', 'ELAD_GUARD_RUN') }

docker run --rm @catalogMount @runLabel `
    --memory 2g --memory-swap 2g `
    --label elad-shopping.dev=1 `
    -v "${repo}\backend:/src/backend" `
    -v "${repo}\certs:/certs:ro" `
    -v elad-shopping-nuget:/root/.nuget/packages `
    -v "${artifactsVolume}:/artifacts" `
    -v /var/run/docker.sock:/var/run/docker.sock `
    -e SHOPPING_CONTAINER_ARTIFACTS=/artifacts `
    -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal `
    -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 `
    -e MSBUILDDISABLENODEREUSE=1 -e DOTNET_CLI_USE_MSBUILD_SERVER=0 -e UseSharedCompilation=false `
    -e DOTNET_gcServer=0 -e DOTNET_GCConserveMemory=5 `
    -w /src/backend $image sh -c $inner
exit $LASTEXITCODE
