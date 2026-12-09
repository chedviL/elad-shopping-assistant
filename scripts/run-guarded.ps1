<#
.SYNOPSIS
  Runs a command with a hard timeout and a memory floor; kills the whole process tree if either trips.

.DESCRIPTION
  Written after a test run froze this machine (memory exhaustion). Guarantees:
  - Output is streamed to log files while running (a partial log survives any hang).
  - On timeout, or when available RAM drops below -MinAvailableMB, the process AND all its
    children (uv → python, docker CLI, dotnet ...) are killed with `taskkill /T /F`.
  - Exit code: the command's own code; 124 = timeout; 125 = memory guard; 126 = failed to start.

.EXAMPLE
  ./scripts/run-guarded.ps1 -TimeoutSeconds 120 -WorkingDirectory ai-service -FilePath uv -Arguments 'run pytest -x tests/test_security.py'
#>
param(
    [Parameter(Mandatory = $true)] [string] $FilePath,
    [string] $Arguments = '',
    [int] $TimeoutSeconds = 300,
    [int] $MinAvailableMB = 500,
    [string] $WorkingDirectory = (Get-Location).Path,
    [string] $LogName = 'run',
    # If set, containers with this label are killed when the guard aborts (a killed `docker run`
    # client does not stop its container). Must be project-scoped: 'elad-shopping.<key>=<value>'
    # or 'com.docker.compose.project=elad-shopping'; anything else is refused.
    [string] $DockerCleanupLabel = ''
)

$ErrorActionPreference = 'Continue'

# Isolation: the guard may only ever kill containers of THIS project. Other projects' containers
# (and any process not started by this script) are never touched: taskkill targets only our own tree.
$allowedLabel = '^(elad-shopping\.[A-Za-z0-9_.-]+=\S+|com\.docker\.compose\.project=elad-shopping)$'
if ($DockerCleanupLabel -and $DockerCleanupLabel -notmatch $allowedLabel) {
    Write-Host "[guard] refusing: -DockerCleanupLabel '$DockerCleanupLabel' is not scoped to this project"
    exit 126
}

$repo = Split-Path -Parent $PSScriptRoot
$logDir = Join-Path $repo '.logs'
New-Item -ItemType Directory -Force $logDir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$outLog = Join-Path $logDir "$LogName-$stamp.out.log"
$errLog = Join-Path $logDir "$LogName-$stamp.err.log"

$resolved = (Get-Command $FilePath -ErrorAction SilentlyContinue).Source
if (-not $resolved) { Write-Host "Command not found: $FilePath"; exit 126 }
$argLine = $Arguments

function Get-AvailableMB { (Get-CimInstance Win32_PerfFormattedData_PerfOS_Memory).AvailableMBytes }

Write-Host "[guard] $FilePath $argLine"
Write-Host "[guard] timeout=${TimeoutSeconds}s minAvailable=${MinAvailableMB}MB availableNow=$(Get-AvailableMB)MB"
Write-Host "[guard] logs: $outLog"

$startArgs = @{
    FilePath = $resolved; WorkingDirectory = (Resolve-Path $WorkingDirectory).Path; NoNewWindow = $true; PassThru = $true
    RedirectStandardOutput = $outLog; RedirectStandardError = $errLog
}
if ($argLine) { $startArgs.ArgumentList = $argLine }
$proc = Start-Process @startArgs
if (-not $proc) { Write-Host '[guard] failed to start'; exit 126 }
$null = $proc.Handle  # cache the handle now, otherwise ExitCode can be lost after exit

$sw = [Diagnostics.Stopwatch]::StartNew()
$reason = $null
$minSeen = [int]::MaxValue
while (-not $proc.HasExited) {
    Start-Sleep -Milliseconds 1000
    $avail = Get-AvailableMB
    if ($avail -lt $minSeen) { $minSeen = $avail }
    if ($sw.Elapsed.TotalSeconds -ge $TimeoutSeconds) { $reason = 'timeout'; break }
    if ($avail -lt $MinAvailableMB) { $reason = "memory guard (available ${avail}MB)"; break }
}

if ($reason) {
    Write-Host "[guard] KILLING process tree $($proc.Id): $reason"
    & taskkill.exe /PID $proc.Id /T /F 2>&1 | Out-Null
    $proc.WaitForExit(10000) | Out-Null
    if ($DockerCleanupLabel) {
        $ids = & docker ps -q --filter "label=$DockerCleanupLabel" 2>$null
        if ($ids) { Write-Host "[guard] killing containers: $ids"; & docker kill $ids 2>&1 | Out-Null }
    }
}

Write-Host "[guard] elapsed=$([int]$sw.Elapsed.TotalSeconds)s lowestAvailable=${minSeen}MB"
Write-Host '----- stdout (tail) -----'
Get-Content $outLog -Tail 60 -ErrorAction SilentlyContinue
$err = Get-Content $errLog -Tail 30 -ErrorAction SilentlyContinue
if ($err) { Write-Host '----- stderr (tail) -----'; $err }

if ($reason -eq 'timeout') { exit 124 }
if ($reason) { exit 125 }
$proc.WaitForExit()
exit $proc.ExitCode
