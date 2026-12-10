<#
.SYNOPSIS
  Stores an Anthropic API key in the local .env (git-ignored) without showing or logging it.
.DESCRIPTION
  Prompts for the key with hidden input, checks its shape, and writes ANTHROPIC_API_KEY=... into the repo-root
  .env (replacing an existing ANTHROPIC_API_KEY line). It never prints the key and never touches any other line.
  It does NOT change LLM_PROVIDER: choosing Anthropic for a run stays an explicit, separate step.
  Run it yourself in your own terminal:  powershell -ExecutionPolicy Bypass -File scripts\set-anthropic-key.ps1
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$target = Join-Path $repo '.env'
if (-not (Test-Path $target)) { Write-Host '.env not found. Create it first with scripts\init-env.ps1.'; exit 1 }

$secure = Read-Host 'Anthropic API key (input hidden)' -AsSecureString
$ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try { $key = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr).Trim() }
finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }

if ($key -notmatch '^sk-ant-[A-Za-z0-9_\-]{20,}$') {
    Write-Host 'This does not look like an Anthropic API key (expected sk-ant-...). Nothing was written.'
    exit 1
}

$lines = [IO.File]::ReadAllLines($target) | Where-Object { $_ -notmatch '^ANTHROPIC_API_KEY=' }
$lines += "ANTHROPIC_API_KEY=$key"
# UTF-8 without BOM, LF: readable by Docker Compose and python-dotenv.
[IO.File]::WriteAllText($target, (($lines -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
$key = $null
Write-Host 'ANTHROPIC_API_KEY saved to .env (value not shown).'
