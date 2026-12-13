<#
.SYNOPSIS
  One-time, idempotent GCP setup for the ELAD Shopping Assistant (master document §15.3): APIs, least-privilege IAM,
  secrets and the database + users. Safe to run again. Prints no secret values.
  Needs: gcloud logged in as a project owner; ANTHROPIC_API_KEY in the repo .env (read, never printed).
#>
. "$PSScriptRoot/config.ps1"

Write-Host '== APIs'
Invoke-Gcloud services enable run.googleapis.com sqladmin.googleapis.com secretmanager.googleapis.com `
    artifactregistry.googleapis.com cloudbuild.googleapis.com iamcredentials.googleapis.com logging.googleapis.com | Out-Null

Write-Host '== IAM (each identity gets only what it uses)'
# Deployer: deploy Cloud Run services and set their invoker policy, write build logs, reach Cloud SQL for the seed.
foreach ($role in 'roles/run.admin', 'roles/logging.logWriter', 'roles/cloudsql.client') {
    Invoke-Gcloud projects add-iam-policy-binding $Gcp.Project "--member=serviceAccount:$($Gcp.BuildSa)" "--role=$role" --condition=None --format=none | Out-Null
}
# ...act as the two runtime identities only (not as any other account)...
foreach ($sa in $Gcp.ApiSa, $Gcp.AiSa) {
    Invoke-Gcloud iam service-accounts add-iam-policy-binding $sa "--member=serviceAccount:$($Gcp.BuildSa)" --role=roles/iam.serviceAccountUser --condition=None --format=none | Out-Null
}
# ...and pull the seed image from this repository only.
Invoke-Gcloud artifacts repositories add-iam-policy-binding $Gcp.Repo "--location=$($Gcp.Region)" "--member=serviceAccount:$($Gcp.BuildSa)" --role=roles/artifactregistry.writer --format=none | Out-Null   # Cloud Build builds and pushes the service images
# API: Cloud SQL client (project-level role, already granted); signs image URLs as itself (docs/IMAGES.md).
Invoke-Gcloud projects add-iam-policy-binding $Gcp.Project "--member=serviceAccount:$($Gcp.ApiSa)" --role=roles/cloudsql.client --condition=None --format=none | Out-Null
Invoke-Gcloud iam service-accounts add-iam-policy-binding $Gcp.ApiSa "--member=serviceAccount:$($Gcp.ApiSa)" --role=roles/iam.serviceAccountTokenCreator --condition=None --format=none | Out-Null

Write-Host '== Secrets'
$envFile = Join-Path $Gcp.RepoRoot '.env'
$anthropic = (Get-Content $envFile | Where-Object { $_ -match '^ANTHROPIC_API_KEY=' } | Select-Object -First 1) -replace '^ANTHROPIC_API_KEY=', ''
if (-not $anthropic.Trim()) { throw 'ANTHROPIC_API_KEY is missing in .env (scripts/set-anthropic-key.ps1).' }
Set-SecretValue anthropic-api-key $anthropic.Trim() -OnlyIfMissing
$anthropic = $null
Set-SecretValue shopping-owner-cookie-key (New-RandomSecret 48) -OnlyIfMissing
Set-SecretValue shopping-db-owner-password (New-RandomSecret 24) -OnlyIfMissing
Set-SecretValue shopping-db-app-password (New-RandomSecret 24) -OnlyIfMissing
$appPassword = Read-SecretValue shopping-db-app-password
$connection = "Host=/cloudsql/$($Gcp.SqlConnection);Database=$($Gcp.Database);Username=$($Gcp.AppUser);Password=$appPassword;Maximum Pool Size=20"
Set-SecretValue shopping-db-connection $connection
$appPassword = $null; $connection = $null
$access = @{
    'shopping-db-connection'     = @($Gcp.ApiSa)
    'shopping-owner-cookie-key'  = @($Gcp.ApiSa)
    'anthropic-api-key'          = @($Gcp.AiSa)
    'gemini-api-key-1'           = @($Gcp.AiSa)
    'shopping-db-owner-password' = @($Gcp.BuildSa)
    'shopping-db-app-password'   = @($Gcp.BuildSa)
}
foreach ($secret in $access.Keys) {
    foreach ($sa in $access[$secret]) {
        Invoke-Gcloud secrets add-iam-policy-binding $secret "--member=serviceAccount:$sa" --role=roles/secretmanager.secretAccessor --condition=None --format=none | Out-Null
    }
}

Write-Host '== Database'
$databases = Invoke-Gcloud sql databases list "--instance=$($Gcp.Instance)" '--format=value(name)'
if ($databases -notcontains $Gcp.Database) { Invoke-Gcloud sql databases create $Gcp.Database "--instance=$($Gcp.Instance)" | Out-Null; Write-Host "  created $($Gcp.Database)" }
$users = Invoke-Gcloud sql users list "--instance=$($Gcp.Instance)" '--format=value(name)'
if ($users -notcontains $Gcp.OwnerUser) {
    # A built-in user is created with the owner password; the app user is created by the seed with narrow grants.
    $ownerPassword = Read-SecretValue shopping-db-owner-password
    Invoke-Gcloud sql users create $Gcp.OwnerUser "--instance=$($Gcp.Instance)" "--password=$ownerPassword" | Out-Null
    $ownerPassword = $null
    Write-Host "  created user $($Gcp.OwnerUser)"
}
Write-Host 'Setup done.'
