<#
.SYNOPSIS
  Creates .env from .env.example with random local-only secrets. Never overwrites an existing .env.
.DESCRIPTION
  Generates POSTGRES_PASSWORD, AI_SERVICE_TOKEN and TOOLS_SERVICE_TOKEN with a cryptographic RNG.
  GEMINI_API_KEY is left empty: paste your own key into .env if you want real Gemini calls.
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$target = Join-Path $repo '.env'
if (Test-Path $target) { Write-Host '.env already exists - left unchanged.'; exit 0 }

function New-Secret([int] $bytes = 32) {
    $buffer = New-Object byte[] $bytes
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($buffer)
    # URL-safe base64 without padding: safe inside connection strings and HTTP headers.
    ([Convert]::ToBase64String($buffer)).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

$generated = @{
    'POSTGRES_PASSWORD'   = New-Secret 24
    'AI_SERVICE_TOKEN'    = New-Secret 32
    'TOOLS_SERVICE_TOKEN' = New-Secret 32
}

$lines = Get-Content (Join-Path $repo '.env.example') | ForEach-Object {
    if ($_ -match '^([A-Z_]+)=$' -and $generated.ContainsKey($Matches[1])) { "$($Matches[1])=$($generated[$Matches[1]])" }
    else { $_ }
}
# UTF-8 without BOM, LF: readable by Docker Compose and python-dotenv.
[IO.File]::WriteAllText($target, (($lines -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
Write-Host "Created $target with generated local secrets. Add GEMINI_API_KEY manually if you have one."
