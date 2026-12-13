<#
.SYNOPSIS
  Deploys the current commit to Cloud Run. The images are built in Cloud Build from exactly that commit
  (`git archive HEAD`), pushed there to Artifact Registry and deployed; smoke checks run at the end.

.DESCRIPTION
  Order: setup.ps1 (once), seed-database.ps1 (once), then deploy.ps1 for every release.
  Why the source travels as a small image: this machine cannot upload to Cloud Storage (filtered network) and large
  image layers time out, but a few-MB layer pushes fine. The source image holds only the committed files, so the
  deployed images match the commit exactly; images are tagged with the commit and a dirty tree is refused.
  Nothing heavy runs locally. Cloud builds use public package sources only (no local CA).
#>
param([switch] $AllowDirty)
. "$PSScriptRoot/config.ps1"
$ErrorActionPreference = 'Continue'   # docker/git write progress to stderr: every step checks its exit code instead
$root = $Gcp.RepoRoot

$dirty = git -C $root status --porcelain -- backend frontend ai-service deploy
if ($dirty -and -not $AllowDirty) { throw "Uncommitted changes under backend/frontend/ai-service/deploy: commit first (or -AllowDirty).`n$dirty" }
if ($dirty) { Write-Warning 'Uncommitted changes are NOT deployed: the build uses the last commit.' }
$commit = (git -C $root rev-parse HEAD).Trim()
$tag = $commit.Substring(0, 12)
$sourceImage = "$($Gcp.Registry)/shopping-source:$tag"

Write-Host "== Source image for commit $commit"
$work = Join-Path $Gcp.WorkDir 'src'
New-Item -ItemType Directory -Force $work | Out-Null
git -C $root archive --format=tar -o (Join-Path $work 'source.tar') $commit
if ($LASTEXITCODE -ne 0) { throw 'git archive failed.' }
Copy-Item "$PSScriptRoot/source.Dockerfile" (Join-Path $work 'Dockerfile') -Force
docker build -q -t $sourceImage $work | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker build (source image) failed.' }
(Invoke-Gcloud auth print-access-token) | docker login -u oauth2accesstoken --password-stdin "https://$($Gcp.Region)-docker.pkg.dev" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker login failed.' }
docker push -q $sourceImage | Out-Null
if ($LASTEXITCODE -ne 0) { throw "docker push failed: $sourceImage" }

Write-Host '== Build + deploy in Cloud Build (as shopping-build)'
$subs = @(
    "_REGION=$($Gcp.Region)", "_API_SERVICE=$($Gcp.ApiService)", "_AI_SERVICE=$($Gcp.AiService)",
    "_SOURCE_IMAGE=$sourceImage", "_REGISTRY=$($Gcp.Registry)", "_TAG=$tag", "_COMMIT=$commit",
    "_API_SA=$($Gcp.ApiSa)", "_AI_SA=$($Gcp.AiSa)", "_API_URL=$($Gcp.ApiUrl)", "_AI_URL=$($Gcp.AiUrl)",
    "_SQL_CONNECTION=$($Gcp.SqlConnection)"
) -join ','
$id = (Invoke-Gcloud builds submit --no-source "--config=$PSScriptRoot/cloudbuild-deploy.yaml" "--region=$($Gcp.Region)" `
    "--service-account=projects/$($Gcp.Project)/serviceAccounts/$($Gcp.BuildSa)" "--substitutions=$subs" --async '--format=value(id)') | Select-Object -Last 1
Write-Host "  build $id"
Wait-CloudBuild $id
Write-Host "Deployed $commit -> $($Gcp.ApiUrl)"
