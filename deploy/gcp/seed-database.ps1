<#
.SYNOPSIS
  Copies the local shopping_demo catalog (R2.2: products, images, search documents with their embeddings) into Cloud SQL.
  Insert-only: when the cloud database already holds the catalog, the restore is skipped and only the runtime role is
  refreshed. No re-import from catalog-data, no re-embedding. Conversations are not copied.
#>
. "$PSScriptRoot/config.ps1"
$ErrorActionPreference = 'Continue'   # docker writes progress to stderr: every step checks its exit code instead
$work = Join-Path $Gcp.WorkDir 'seed'
New-Item -ItemType Directory -Force $work | Out-Null
Copy-Item "$PSScriptRoot/seed/Dockerfile", "$PSScriptRoot/seed/seed.sh" $work -Force

Write-Host '== Dump shopping_demo (local)'
$dump = Join-Path $work 'shopping.sql'
# Dump inside the container and copy the file out: piping through PowerShell 5.1 would re-encode the Hebrew text.
docker exec elad-shopping-postgres-1 sh -c 'pg_dump -U "$POSTGRES_USER" -d shopping_demo --no-owner --no-privileges --exclude-table-data=public.conversations --exclude-table-data=public.conversation_messages --exclude-table-data=public.skeleton_items -f /tmp/shopping-seed.sql'
if ($LASTEXITCODE -ne 0) { throw 'pg_dump failed.' }
docker cp elad-shopping-postgres-1:/tmp/shopping-seed.sql $dump | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker cp failed.' }
docker exec elad-shopping-postgres-1 rm -f /tmp/shopping-seed.sql
$hash = (Get-FileHash $dump -Algorithm SHA256).Hash.Substring(0, 12).ToLowerInvariant()
$image = "$($Gcp.Registry)/shopping-seed:$hash"

Write-Host "== Seed image $image"
docker build -q -t $image $work | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker build failed.' }
(Invoke-Gcloud auth print-access-token) | docker login -u oauth2accesstoken --password-stdin "https://$($Gcp.Region)-docker.pkg.dev" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker login failed.' }
docker push -q $image | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker push failed.' }

Write-Host '== Restore in Cloud Build (as shopping-build)'
$subs = "_SEED_IMAGE=$image,_SQL_CONNECTION=$($Gcp.SqlConnection),_DATABASE=$($Gcp.Database),_OWNER_USER=$($Gcp.OwnerUser),_APP_USER=$($Gcp.AppUser)"
$id = (Invoke-Gcloud builds submit --no-source "--config=$PSScriptRoot/cloudbuild-seed.yaml" "--region=$($Gcp.Region)" `
    "--service-account=projects/$($Gcp.Project)/serviceAccounts/$($Gcp.BuildSa)" "--substitutions=$subs" --async '--format=value(id)') | Select-Object -Last 1
Write-Host "  build $id"
Wait-CloudBuild $id
Write-Host 'Seed done.'
