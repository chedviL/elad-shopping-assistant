# Shared, non-secret settings for the GCP scripts (master document §15). Dot-source it: . "$PSScriptRoot/config.ps1"
$ErrorActionPreference = 'Stop'
$Gcp = [ordered]@{
    Project       = 'shopping-assistant-517221'
    ProjectNumber = '1026545748360'
    Region        = 'me-west1'
    Instance      = 'shopping-db'
    Database      = 'shopping'
    OwnerUser     = 'shopping_owner'   # restores and future migrations (build only)
    AppUser       = 'shopping_app'     # the running API: read/write on tables, nothing else
    Repo          = 'shopping-containers'
    ApiService    = 'shopping-api'     # public: storefront + API (.NET serves Angular)
    AiService     = 'shopping-ai'      # private: only shopping-api may invoke it
    ApiSa         = 'shopping-api@shopping-assistant-517221.iam.gserviceaccount.com'
    AiSa          = 'shopping-ai@shopping-assistant-517221.iam.gserviceaccount.com'
    BuildSa       = 'shopping-build@shopping-assistant-517221.iam.gserviceaccount.com'
}
$Gcp.Registry      = "$($Gcp.Region)-docker.pkg.dev/$($Gcp.Project)/$($Gcp.Repo)"
$Gcp.ApiUrl        = "https://$($Gcp.ApiService)-$($Gcp.ProjectNumber).$($Gcp.Region).run.app"
$Gcp.AiUrl         = "https://$($Gcp.AiService)-$($Gcp.ProjectNumber).$($Gcp.Region).run.app"
$Gcp.SqlConnection = "$($Gcp.Project):$($Gcp.Region):$($Gcp.Instance)"
$Gcp.RepoRoot      = (Resolve-Path "$PSScriptRoot/../..").Path
$Gcp.WorkDir       = Join-Path $Gcp.RepoRoot '.local/deploy'   # git-ignored

# TLS-inspecting local networks: gcloud's token refresh needs the local CA (scripts/collect-local-ca.ps1).
$bundle = Join-Path $Gcp.RepoRoot 'certs/local-ca-bundle.crt'
if (Test-Path $bundle) { $env:REQUESTS_CA_BUNDLE = $bundle; $env:SSL_CERT_FILE = $bundle }

function Invoke-Gcloud {
    # gcloud with the project pinned; throws on failure. Never pass secret values as arguments: use -SecretFile.
    param([Parameter(ValueFromRemainingArguments = $true)][string[]] $Arguments)
    $ErrorActionPreference = 'Continue'   # gcloud writes progress to stderr; only the exit code decides
    $output = & gcloud @Arguments "--project=$($Gcp.Project)" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "gcloud $($Arguments[0..2] -join ' ') failed:`n$($output | Out-String)" }
    return $output | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] }
}

function Test-Gcloud {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]] $Arguments)
    $ErrorActionPreference = 'Continue'
    & gcloud @Arguments "--project=$($Gcp.Project)" *> $null
    return $LASTEXITCODE -eq 0
}

function New-RandomSecret([int] $Bytes = 32) {
    $buffer = New-Object byte[] $Bytes
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); try { $rng.GetBytes($buffer) } finally { $rng.Dispose() }
    return [Convert]::ToBase64String($buffer)
}

function Set-SecretValue {
    # Creates the secret if missing and adds a version from a value that never touches the command line or the console.
    param([string] $Name, [string] $Value, [switch] $OnlyIfMissing)
    $exists = Test-Gcloud secrets describe $Name
    if ($exists -and $OnlyIfMissing) { Write-Host "  secret $Name exists (kept)"; return }
    if (-not $exists) { Invoke-Gcloud secrets create $Name --replication-policy=automatic | Out-Null }
    New-Item -ItemType Directory -Force $Gcp.WorkDir | Out-Null
    $file = Join-Path $Gcp.WorkDir ".secret-$([guid]::NewGuid().ToString('N'))"
    try {
        [IO.File]::WriteAllText($file, $Value, (New-Object Text.UTF8Encoding $false))
        Invoke-Gcloud secrets versions add $Name "--data-file=$file" | Out-Null
    } finally { Remove-Item -Force $file -ErrorAction SilentlyContinue }
    Write-Host "  secret $Name updated (value not shown)"
}

function Read-SecretValue([string] $Name) {
    return (Invoke-Gcloud secrets versions access latest "--secret=$Name") -join "`n"
}

function Wait-CloudBuild([string] $BuildId) {
    while ($true) {
        $status = (Invoke-Gcloud builds describe $BuildId "--region=$($Gcp.Region)" '--format=value(status)') -join ''
        if ($status -notin @('QUEUED', 'WORKING', 'PENDING')) { break }
        Start-Sleep -Seconds 10
    }
    $log = Invoke-Gcloud logging read "resource.type=build AND resource.labels.build_id=$BuildId" '--format=value(textPayload)' '--order=asc' '--limit=400'
    $log | Where-Object { $_ } | Select-Object -Last 60 | ForEach-Object { Write-Host "  | $_" }
    if ($status -ne 'SUCCESS') { throw "Cloud Build $BuildId ended with $status." }
}
