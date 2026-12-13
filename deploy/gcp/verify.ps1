<#
.SYNOPSIS
  Verifies the live deployment from inside Google Cloud (Cloud Build), as an anonymous visitor: which commit each
  service runs, the whole catalog and every signed image (verify/verify_live.py), and a browser pass over the store
  and the advisor on desktop and mobile (verify/browser.mjs, ~5 real advisor turns). Screenshots are copied to
  .local/verify/<build>/. Read-only: changes nothing in the deployment or the database (except the conversations the
  browser pass itself creates).
#>
. "$PSScriptRoot/config.ps1"
$ErrorActionPreference = 'Continue'
$root = $Gcp.RepoRoot
$tag = (git -C $root rev-parse HEAD).Trim().Substring(0, 12)
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$verifyImage = "$($Gcp.Registry)/shopping-verify:$stamp"
$shotsImage = "$($Gcp.Registry)/shopping-verify-shots:$stamp"

$work = Join-Path $Gcp.WorkDir 'verify'
New-Item -ItemType Directory -Force $work | Out-Null
Copy-Item "$PSScriptRoot/verify/verify_live.py", "$PSScriptRoot/verify/browser.mjs" $work -Force
"FROM busybox:1.37.0`nCOPY verify_live.py browser.mjs /verify/`nENTRYPOINT [`"sh`", `"-c`", `"cp /verify/* /workspace/ && chmod 777 /workspace`"]`n" |
    Set-Content -Encoding ascii (Join-Path $work 'Dockerfile')
docker build -q -t $verifyImage $work | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker build (verify image) failed.' }
(Invoke-Gcloud auth print-access-token) | docker login -u oauth2accesstoken --password-stdin "https://$($Gcp.Region)-docker.pkg.dev" | Out-Null
docker push -q $verifyImage | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker push (verify image) failed.' }

$subs = @(
    "_VERIFY_IMAGE=$verifyImage", "_SHOTS_IMAGE=$shotsImage", "_REGION=$($Gcp.Region)", "_TAG=$tag",
    "_API_SERVICE=$($Gcp.ApiService)", "_AI_SERVICE=$($Gcp.AiService)", "_API_URL=$($Gcp.ApiUrl)", "_AI_URL=$($Gcp.AiUrl)"
) -join ','
$id = (Invoke-Gcloud builds submit --no-source "--config=$PSScriptRoot/cloudbuild-verify.yaml" "--region=$($Gcp.Region)" `
    "--service-account=projects/$($Gcp.Project)/serviceAccounts/$($Gcp.BuildSa)" "--substitutions=$subs" --async '--format=value(id)') | Select-Object -Last 1
Write-Host "== Verify build $id (expects commit $tag)"
try { Wait-CloudBuild $id } catch { $failed = $_ }

$log = Invoke-Gcloud logging read "resource.type=build AND resource.labels.build_id=$id" '--format=value(textPayload)' '--order=asc' '--limit=3000'
$noise = 'Pulling|Pull complete|Verifying Checksum|Download complete|Already exists|Digest:|Status: Downloaded|Waiting|Preparing|Pushed|Layer already|Starting Step|Finished Step|^\s*$'
$keep = $log | Where-Object { $_ -and $_ -notmatch $noise }
$out = Join-Path $root ".local/verify/$stamp"
New-Item -ItemType Directory -Force $out | Out-Null
$keep | Set-Content -Encoding utf8 (Join-Path $out 'log.txt')
$keep | ForEach-Object { Write-Host "  | $_" }

docker pull -q $shotsImage | Out-Null
if ($LASTEXITCODE -eq 0) {
    $cid = (docker create $shotsImage sh).Trim()
    docker cp "${cid}:/shots/." $out | Out-Null
    docker rm $cid | Out-Null
    Write-Host "Screenshots: $out"
}
if ($failed) { throw $failed }
