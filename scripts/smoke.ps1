<#
.SYNOPSIS
  End-to-end smoke test of the Phase 1 walking skeleton against a RUNNING Docker Compose stack.

.DESCRIPTION
  Proves every hop with real calls (no mocks):
    Angular proxy (optional) -> .NET -> PostgreSQL + pgvector
                                .NET -> Python AI service -> .NET internal tool -> PostgreSQL
  Also checks two safety properties: internal tool routes reject calls without a service token,
  and the Python service is not published on the host.

  Every HTTP call has a timeout. Exit code 0 = all checks passed, 1 = at least one failed.

.EXAMPLE
  docker compose up -d --build
  ./scripts/smoke.ps1
  ./scripts/smoke.ps1 -FrontendUrl http://localhost:4200   # also via the Angular dev proxy (ng serve running)
#>
param(
    [string] $ApiUrl = 'http://localhost:5080',
    [string] $FrontendUrl = '',
    [int] $TimeoutSec = 90
)

$ErrorActionPreference = 'Stop'
$script:failed = 0

function Write-Check([string] $name, [bool] $ok, [string] $detail = '') {
    if ($ok) { Write-Host "[PASS] $name $detail" -ForegroundColor Green }
    else { Write-Host "[FAIL] $name $detail" -ForegroundColor Red; $script:failed++ }
}

function Invoke-Api([string] $method, [string] $url, $body = $null, [hashtable] $headers = @{}) {
    $params = @{ Method = $method; Uri = $url; TimeoutSec = $TimeoutSec; UseBasicParsing = $true; Headers = $headers }
    if ($null -ne $body) {
        # Explicit UTF-8 bytes: Windows PowerShell 5.1 would otherwise send the body in the ANSI code page.
        $params.Body = [Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Depth 10 -Compress))
        $params.ContentType = 'application/json; charset=utf-8'
    }
    try {
        $r = Invoke-WebRequest @params
        $text = [Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray())
        return [pscustomobject]@{ Status = [int]$r.StatusCode; Text = $text }
    }
    catch [System.Net.WebException] {
        $resp = $_.Exception.Response
        if ($null -eq $resp) { return [pscustomobject]@{ Status = 0; Text = $_.Exception.Message } }
        return [pscustomobject]@{ Status = [int]$resp.StatusCode; Text = '' }
    }
}

Write-Host "Smoke test against $ApiUrl"

# 1-2. .NET health
$live = Invoke-Api GET "$ApiUrl/health/live"
Write-Check '.NET /health/live' ($live.Status -eq 200) "(HTTP $($live.Status))"
$ready = Invoke-Api GET "$ApiUrl/health/ready"
Write-Check '.NET /health/ready (includes PostgreSQL)' ($ready.Status -eq 200) "(HTTP $($ready.Status))"

# 3. Aggregated status: .NET -> PostgreSQL/pgvector and .NET -> Python
$st = Invoke-Api GET "$ApiUrl/api/system/status"
if ($st.Status -eq 200) {
    $s = $st.Text | ConvertFrom-Json
    Write-Check '.NET -> PostgreSQL' ([bool]$s.database.ok) "($($s.databaseInfo.serverVersion))"
    Write-Check 'pgvector extension' ($null -ne $s.databaseInfo.pgvectorVersion) "($($s.databaseInfo.pgvectorVersion))"
    Write-Check '.NET -> Python AI service' ([bool]$s.aiService.ok) "(LLM $($s.aiServiceInfo.llmProvider)/$($s.aiServiceInfo.llmModel))"
}
else { Write-Check '/api/system/status' $false "(HTTP $($st.Status))" }

# 4. Indexing: .NET -> Python -> embeddings -> .NET stores vectors
$ix = Invoke-Api POST "$ApiUrl/api/skeleton/index" @{}
if ($ix.Status -eq 200) {
    $i = $ix.Text | ConvertFrom-Json
    Write-Check 'Indexing (embeddings stored)' ($i.indexed -eq $i.requested) "(indexed $($i.indexed)/$($i.requested), model $($i.embeddingModel))"
}
else { Write-Check 'Indexing' $false "(HTTP $($ix.Status))" }

# 5. Full flow: .NET -> Python -> LLM -> tool call back into .NET -> PostgreSQL; plus pgvector nearest
$run = Invoke-Api POST "$ApiUrl/api/skeleton/run" @{ message = 'What is the price and stock of SKL-001?' }
if ($run.Status -eq 200) {
    $r = $run.Text | ConvertFrom-Json
    $tool = @($r.toolCalls | Where-Object { $_.name -eq 'lookup_test_sku' -and $_.status -eq 'ok' })
    Write-Check 'Python -> .NET tool call' ($tool.Count -ge 1) "($(@($r.toolCalls).Count) tool call(s))"
    Write-Check 'Tool facts from DB (price 249.90)' ($tool.Count -ge 1 -and [decimal]$tool[0].result.item.price -eq 249.90)
    Write-Check 'pgvector nearest query' ($r.nearest.status -eq 'ok' -and @($r.nearest.items).Count -gt 0) "($(@($r.nearest.items).Count) items)"
    Write-Check 'Answer returned' (-not [string]::IsNullOrWhiteSpace($r.answer)) "(correlation $($r.correlationId))"
}
else { Write-Check '/api/skeleton/run' $false "(HTTP $($run.Status))" }

# 6. Safety: internal tool route without a service token must be rejected
$noAuth = Invoke-Api POST "$ApiUrl/internal/tools/skeleton/lookup-sku" @{ sku = 'SKL-001' }
Write-Check 'Internal tool route rejects missing token' ($noAuth.Status -eq 401) "(HTTP $($noAuth.Status))"

# 7. Safety: Python must not be reachable from the host (only .NET talks to it)
# Two independent checks: no host port binding in Docker, and nothing answers on localhost:8000.
# (Not `docker compose port`: for an unpublished port it prints "invalid IP:0" instead of nothing.)
$aiId = (docker compose ps -q ai-service 2>$null)
$bindings = if ($aiId) { docker inspect $aiId --format '{{json .HostConfig.PortBindings}}' 2>$null } else { '' }
$noBinding = [bool]$aiId -and ($bindings -eq '{}' -or $bindings -eq 'null')
$tcpOpen = $false
try { $tcp = New-Object Net.Sockets.TcpClient; $tcpOpen = $tcp.ConnectAsync('127.0.0.1', 8000).Wait(2000) -and $tcp.Connected; $tcp.Close() } catch { $tcpOpen = $false }
Write-Check 'Python service not published on host' ($noBinding -and -not $tcpOpen) "(bindings=$bindings, localhost:8000 open=$tcpOpen)"

# 8. Optional: Angular dev server proxies /api to .NET
if ($FrontendUrl) {
    $fe = Invoke-Api GET "$FrontendUrl/api/system/status"
    Write-Check 'Angular proxy -> .NET' ($fe.Status -eq 200) "(HTTP $($fe.Status))"
}

if ($script:failed -gt 0) { Write-Host "$script:failed check(s) FAILED" -ForegroundColor Red; exit 1 }
Write-Host 'All smoke checks passed' -ForegroundColor Green
exit 0
