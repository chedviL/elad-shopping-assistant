<#
.SYNOPSIS
  Backs up the Cloud SQL database (full pg_dump, pushed as a private image to Artifact Registry) and then applies the
  auth migration 20261214040902_UserAccountsAndConversationHistory, in one Cloud Build run as shopping-build.
.DESCRIPTION
  Never at application startup. The migration is the EF idempotent script (migrate/migration.sql, regenerate with
  `dotnet-ef migrations script 20261211092433_PublicConversations 20261214040902_UserAccountsAndConversationHistory
  --idempotent`): additive and non-destructive; the catalog fingerprint is printed before and after.
  The free-trial Cloud SQL instance has no managed backups, so the backup is a logical dump:
  image  <registry>/shopping-dbbackup:<stamp>  holding /backup/shopping.dump (pg_dump -Fc), toc.txt, fingerprint.txt.
  Restore (only on the owner's decision): pg_restore --clean --if-exists --no-owner -d shopping /backup/shopping.dump.
#>
. "$PSScriptRoot/config.ps1"
$ErrorActionPreference = 'Continue'
$work = Join-Path $Gcp.WorkDir 'migrate'
New-Item -ItemType Directory -Force $work | Out-Null
Copy-Item "$PSScriptRoot/migrate/Dockerfile", "$PSScriptRoot/migrate/migrate.sh", "$PSScriptRoot/migrate/migration.sql" $work -Force
$hash = (Get-FileHash (Join-Path $work 'migration.sql') -Algorithm SHA256).Hash.Substring(0, 12).ToLowerInvariant()
$image = "$($Gcp.Registry)/shopping-migrate:$hash"
$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')
$backup = "$($Gcp.Registry)/shopping-dbbackup:$stamp"
Write-Host "== Migration image $image"
docker build -q -t $image $work | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker build failed.' }
(Invoke-Gcloud auth print-access-token) | docker login -u oauth2accesstoken --password-stdin "https://$($Gcp.Region)-docker.pkg.dev" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker login failed.' }
docker push -q $image | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker push failed.' }
Write-Host "== Backup ($backup), then migrate, in Cloud Build (as shopping-build)"
$subs = "_MIGRATE_IMAGE=$image,_BACKUP_IMAGE=$backup,_PG_IMAGE=pgvector/pgvector:1.0.0-pg18,_SQL_CONNECTION=$($Gcp.SqlConnection),_DATABASE=$($Gcp.Database),_OWNER_USER=$($Gcp.OwnerUser),_APP_USER=$($Gcp.AppUser)"
$id = (Invoke-Gcloud builds submit --no-source "--config=$PSScriptRoot/cloudbuild-migrate.yaml" "--region=$($Gcp.Region)" `
    "--service-account=projects/$($Gcp.Project)/serviceAccounts/$($Gcp.BuildSa)" "--substitutions=$subs" --async '--format=value(id)') | Select-Object -Last 1
Write-Host "  build $id"
Wait-CloudBuild $id
Write-Host "Migration done. Backup image: $backup"
