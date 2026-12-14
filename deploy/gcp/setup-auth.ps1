<#
.SYNOPSIS
  One-time setup for sign-in (docs/AUTHENTICATION.md §12): the Data Protection key-ring certificate.
.DESCRIPTION
  Creates a self-signed RSA-3072 certificate in memory (never in a certificate store, a file in Git or the console),
  stores its PFX (base64, no password) as the secret shopping-dp-key-certificate, and grants only the API service
  account secretAccessor on that one secret. Idempotent: an existing secret is kept (replacing it would make the
  stored key ring unreadable and sign everybody out).
#>
. "$PSScriptRoot/config.ps1"
$ErrorActionPreference = 'Stop'
$secret = 'shopping-dp-key-certificate'
if (Test-Gcloud secrets describe $secret) {
    Write-Host "  secret $secret exists (kept)"
} else {
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    $req = New-Object Security.Cryptography.X509Certificates.CertificateRequest(
        'CN=forma-shopping data protection', $rsa, [Security.Cryptography.HashAlgorithmName]::SHA256,
        [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $now = [DateTimeOffset]::UtcNow
    $cert = $req.CreateSelfSigned($now.AddDays(-1), $now.AddYears(10))
    $pfx = [Convert]::ToBase64String($cert.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx))
    Set-SecretValue -Name $secret -Value $pfx
    $pfx = $null; $cert.Dispose(); $rsa.Dispose()
}
Invoke-Gcloud secrets add-iam-policy-binding $secret "--member=serviceAccount:$($Gcp.ApiSa)" --role=roles/secretmanager.secretAccessor --condition=None --format=none | Out-Null
Write-Host "  $($Gcp.ApiSa) can read $secret"
