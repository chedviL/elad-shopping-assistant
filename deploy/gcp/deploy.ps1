<#
.SYNOPSIS
  Builds the two service images from the current commit, pushes them to Artifact Registry and deploys them to Cloud Run
  through Cloud Build (deploy/gcp/cloudbuild-deploy.yaml), then runs the smoke checks there.

.DESCRIPTION
  Order: setup.ps1 (once), seed-database.ps1 (once), then deploy.ps1 for every release.
  Images are tagged with the git commit; a dirty working tree is refused unless -AllowDirty (the tag would lie).
  Builds run through scripts/run-guarded.ps1 (memory floor + hard timeout). The local CA is used for downloads during
  the build only: neither runtime image trusts it.
#>
param(
    [switch] $SkipBuild,     # redeploy images already pushed for this commit
    [switch] $AllowDirty
)
. "$PSScriptRoot/config.ps1"
$ErrorActionPreference = 'Continue'   # docker/git write progress to stderr: every step checks its exit code instead
$root = $Gcp.RepoRoot
$guard = Join-Path $root 'scripts/run-guarded.ps1'

$dirty = git -C $root status --porcelain -- backend frontend ai-service deploy
if ($dirty -and -not $AllowDirty) { throw "Uncommitted changes under backend/frontend/ai-service/deploy: commit first (or -AllowDirty).`n$dirty" }
$tag = (git -C $root rev-parse --short=12 HEAD).Trim()
if ($dirty) { $tag = "$tag-dirty" }
$apiImage = "$($Gcp.Registry)/$($Gcp.ApiService):$tag"
$aiImage = "$($Gcp.Registry)/$($Gcp.AiService):$tag"

if (-not $SkipBuild) {
    Write-Host "== Build $apiImage"
    # One stage at a time (BuildKit would run the Angular and .NET stages in parallel: too much memory on a small
    # machine); each later step reuses the cached stages.
    foreach ($target in @('web', 'build', 'runtime')) {
        & $guard -TimeoutSeconds 1800 -WorkingDirectory $root -LogName "deploy-api-$target" -FilePath docker `
            -Arguments "build -f backend/Dockerfile --build-arg INCLUDE_LOCAL_CA=true --target $target -t $apiImage ."
        if ($LASTEXITCODE -ne 0) { throw "API image build failed at stage $target ($LASTEXITCODE)." }
    }

    Write-Host "== Build $aiImage"
    & $guard -TimeoutSeconds 1200 -WorkingDirectory $root -LogName deploy-ai-build -FilePath docker `
        -Arguments "build -f ai-service/Dockerfile --build-arg INCLUDE_LOCAL_CA=true --build-arg RUNTIME_LOCAL_CA=false -t $aiImage ."
    if ($LASTEXITCODE -ne 0) { throw "AI image build failed ($LASTEXITCODE)." }

    # Neither runtime image may trust the local (TLS-inspection) CA.
    $extra = docker run --rm --entrypoint sh $aiImage -c 'ls /usr/local/share/ca-certificates/ 2>/dev/null | wc -l'
    if ("$extra".Trim() -ne '0') { throw 'The AI image still carries local CA certificates.' }

    Write-Host '== Push'
    (Invoke-Gcloud auth print-access-token) | docker login -u oauth2accesstoken --password-stdin "https://$($Gcp.Region)-docker.pkg.dev" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'docker login failed.' }
    foreach ($image in @($apiImage, $aiImage)) {
        $pushed = $false
        foreach ($attempt in 1..4) {   # large layers through the local filtering proxy can time out: retry, layers resume
            docker push -q $image | Out-Null
            if ($LASTEXITCODE -eq 0) { $pushed = $true; break }
            Write-Host "  push attempt $attempt failed, retrying"
        }
        if (-not $pushed) { throw "docker push failed: $image" }
        Write-Host "  pushed $image"
    }
}

Write-Host '== Deploy in Cloud Build (as shopping-build)'
$subs = @(
    "_REGION=$($Gcp.Region)", "_API_SERVICE=$($Gcp.ApiService)", "_AI_SERVICE=$($Gcp.AiService)",
    "_API_IMAGE=$apiImage", "_AI_IMAGE=$aiImage", "_API_SA=$($Gcp.ApiSa)", "_AI_SA=$($Gcp.AiSa)",
    "_API_URL=$($Gcp.ApiUrl)", "_AI_URL=$($Gcp.AiUrl)", "_SQL_CONNECTION=$($Gcp.SqlConnection)"
) -join ','
$id = (Invoke-Gcloud builds submit --no-source "--config=$PSScriptRoot/cloudbuild-deploy.yaml" "--region=$($Gcp.Region)" `
    "--service-account=projects/$($Gcp.Project)/serviceAccounts/$($Gcp.BuildSa)" "--substitutions=$subs" --async '--format=value(id)') | Select-Object -Last 1
Write-Host "  build $id"
Wait-CloudBuild $id
Write-Host "Deployed $tag -> $($Gcp.ApiUrl)"
