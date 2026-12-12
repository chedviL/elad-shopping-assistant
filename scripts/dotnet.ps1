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
#
# Optional overrides (all default to the values above; used by the evaluation suite running from a separate git worktree
# so it never shares build output, labels or containers with a parallel development session):
#   ELAD_DOTNET_ARTIFACTS_VOLUME  Docker volume for Linux build output   (default elad-shopping-dotnet-artifacts)
#   ELAD_DOTNET_CONTAINER_LABEL   label of the SDK container            (default elad-shopping.dev=1; must be elad-shopping.*)
#   ELAD_CATALOG_DATA_DIR         host folder with catalog releases     (default <repo>\catalog-data), mounted read-only
#   ELAD_CERTS_DIR                host folder with extra CA certificates (default <repo>\certs)
#   ELAD_EVAL_IO_DIR              host folder of a prepared evaluation run, mounted at /src/eval-io (EVAL_IO_DIR)
$artifactsVolume = if ($env:ELAD_DOTNET_ARTIFACTS_VOLUME) { $env:ELAD_DOTNET_ARTIFACTS_VOLUME } else { 'elad-shopping-dotnet-artifacts' }
$containerLabel = if ($env:ELAD_DOTNET_CONTAINER_LABEL) { $env:ELAD_DOTNET_CONTAINER_LABEL } else { 'elad-shopping.dev=1' }
if ($containerLabel -notmatch '^elad-shopping\.[A-Za-z0-9_.-]+=\S+$') { Write-Host "Refusing container label '$containerLabel'"; exit 126 }
$catalogDir = if ($env:ELAD_CATALOG_DATA_DIR) { $env:ELAD_CATALOG_DATA_DIR } else { "${repo}\catalog-data" }
$certsDir = if ($env:ELAD_CERTS_DIR) { $env:ELAD_CERTS_DIR } else { "${repo}\certs" }
$catalogMount = @()
if (Test-Path $catalogDir) { $catalogMount = @('-v', "${catalogDir}:/src/catalog-data:ro", '-e', 'CATALOG_DATA_DIR=/src/catalog-data', '-e', 'REQUIRE_R22_CATALOG=1') }
# Real Gemini vectors exported by the indexing job (python -m app.indexing index --export / embed-queries): when they exist,
# the G3 real-embedding tests must run (a missing or broken file fails them instead of skipping).
if (Test-Path "${catalogDir}\embeddings\r2.2-documents.gemini-embedding-2.768.task-prefix-v1.json") { $catalogMount += @('-e', 'REQUIRE_R22_EMBEDDINGS=1') }
if ($env:ELAD_EVAL_IO_DIR) { $catalogMount += @('-v', "$($env:ELAD_EVAL_IO_DIR):/src/eval-io", '-e', 'EVAL_IO_DIR=/src/eval-io') }
# ELAD_EVAL_LIVE_PORT  live evaluation host only: publishes this port on 127.0.0.1 (never on other interfaces) and passes
#                      it as EVAL_LIVE_PORT (backend/Shopping.Tests.Integration/Evaluation/EvaluationLiveHost.cs).
if ($env:ELAD_EVAL_LIVE_PORT) {
    if ($env:ELAD_EVAL_LIVE_PORT -notmatch '^[0-9]{4,5}$') { Write-Host "Refusing live port '$($env:ELAD_EVAL_LIVE_PORT)'"; exit 126 }
    $catalogMount += @('-p', "127.0.0.1:$($env:ELAD_EVAL_LIVE_PORT):$($env:ELAD_EVAL_LIVE_PORT)", '-e', "EVAL_LIVE_PORT=$($env:ELAD_EVAL_LIVE_PORT)")
}

# Under scripts/run-guarded.ps1 the container also carries the guard's per-run label, so an aborted run stops
# exactly this container (and nothing else).
$runLabel = @()
# The id also goes into the container, so Testcontainers labels the test databases with it.
if ($env:ELAD_GUARD_RUN) { $runLabel = @('--label', "elad-shopping.run=$($env:ELAD_GUARD_RUN)", '-e', 'ELAD_GUARD_RUN') }

docker run --rm @catalogMount @runLabel `
    --memory 2g --memory-swap 2g `
    --label $containerLabel `
    -v "${repo}\backend:/src/backend" `
    -v "${certsDir}:/certs:ro" `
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
