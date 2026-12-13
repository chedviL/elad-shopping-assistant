<#
.SYNOPSIS
  Local development only: writes a short-lived (1 hour) access token of YOUR gcloud login to .local/gcloud-access-token,
  for the demo API to sign product image URLs as shopping-api (docker-compose.images-local.yml, Images:Credentials=token-file).
  Your account needs roles/iam.serviceAccountTokenCreator on the shopping-api service account (not on the project).
  The token is never printed. Run again when it expires; the API re-reads the file on every signature.
#>
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$bundle = Join-Path $repoRoot 'certs\local-ca-bundle.crt'
if (Test-Path $bundle) { $env:REQUESTS_CA_BUNDLE = $bundle; $env:SSL_CERT_FILE = $bundle }   # TLS-inspecting networks
$dir = Join-Path $repoRoot '.local'
New-Item -ItemType Directory -Force $dir | Out-Null
$token = (gcloud auth print-access-token 2>$null)
if ($LASTEXITCODE -ne 0 -or -not $token) { Write-Error "gcloud auth print-access-token failed: run 'gcloud auth login' first."; exit 1 }
$file = Join-Path $dir 'gcloud-access-token'
[IO.File]::WriteAllText($file, $token.Trim(), (New-Object Text.UTF8Encoding $false))
icacls $file /inheritance:r /grant:r "$($env:USERNAME):(R,W)" | Out-Null
Write-Host "Wrote $file (valid about one hour)."
