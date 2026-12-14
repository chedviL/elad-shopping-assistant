<#
.SYNOPSIS
  Moves all API traffic to the candidate revision (tag candidate) after it passed the checks, or to a named revision.
.EXAMPLE
  ./promote.ps1                                  # 100% to the revision tagged candidate
  ./promote.ps1 -Revision shopping-api-00008-mjt # rollback: 100% to that revision
#>
param([string] $Revision)
. "$PSScriptRoot/config.ps1"
$ErrorActionPreference = 'Stop'
if (-not $Revision) {
    $json = Invoke-Gcloud run services describe $Gcp.ApiService "--region=$($Gcp.Region)" '--format=json(status.traffic)' | Out-String | ConvertFrom-Json
    $Revision = ($json.status.traffic | Where-Object { $_.tag -eq 'candidate' } | Select-Object -First 1).revisionName
}
if (-not $Revision) { throw 'No revision tagged candidate.' }
Invoke-Gcloud run services update-traffic $Gcp.ApiService "--region=$($Gcp.Region)" "--to-revisions=$Revision=100" --async --quiet | Out-Null
Write-Host "100% of $($Gcp.ApiService) traffic -> $Revision"
