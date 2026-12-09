<#
.SYNOPSIS
  Builds certs/local-ca-bundle.crt from TLS-inspection root CAs found on this machine
  (e.g. NetFree, Avast Web Shield). Docker builds and local Python tooling use it so
  HTTPS works behind such proxies. The output is gitignored and machine-specific.
  On machines without TLS inspection this script is not needed.
#>
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$out = Join-Path $repoRoot 'certs\local-ca-bundle.crt'
$candidates = @(
    'C:\ProgramData\NetFree\CA\netfree-ca-bundle-curl.crt',
    'C:\ProgramData\Avast Software\Avast\wscert.pem'
)
$found = $candidates | Where-Object { Test-Path $_ }
if (-not $found) { Write-Host 'No known TLS-inspection CA found; nothing to do.'; exit 0 }
$content = ($found | ForEach-Object { (Get-Content -Raw $_).Trim() }) -join "`n"
# LF line endings, no BOM: required by update-ca-certificates inside Linux containers.
[IO.File]::WriteAllText($out, ($content -replace "`r`n", "`n") + "`n", (New-Object Text.UTF8Encoding $false))
Write-Host "Wrote $out from:"; $found | ForEach-Object { Write-Host "  $_" }
