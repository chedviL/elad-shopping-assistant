namespace Shopping.Infrastructure.Images;

/// <summary>
/// Signed image URLs (docs/IMAGES.md). The bucket stays private (Public Access Prevention enforced): the API signs a short-lived
/// V4 GET URL per object with the identity of <see cref="ServiceAccount"/>, through IAM <c>signBlob</c>. No key material
/// exists in configuration.
/// </summary>
public sealed class ImageSigningOptions
{
    public const string SectionName = "Images";
    public const string SignerNone = "none";
    public const string SignerGcs = "gcs";
    /// <summary>Cloud Run: an access token for the service's own account from the metadata server.</summary>
    public const string CredentialsMetadata = "metadata";
    /// <summary>
    /// Local development only (StartupGuards): the developer's own gcloud ADC file (<c>authorized_user</c>), mounted read-only.
    /// The developer's account calls signBlob on <see cref="ServiceAccount"/>, so the URL is still signed as that account.
    /// </summary>
    public const string CredentialsAdcFile = "adc-file";
    /// <summary>
    /// Local development only (StartupGuards): a short-lived access token of the developer (<c>gcloud auth print-access-token</c>,
    /// one hour), written by <c>scripts/images-dev-token.ps1</c> and mounted read-only. Re-read on every use, so refreshing the
    /// file is enough. Nothing long-lived enters the container.
    /// </summary>
    public const string CredentialsTokenFile = "token-file";

    /// <summary><c>none</c> (placeholders) or <c>gcs</c>.</summary>
    public string Signer { get; set; } = SignerNone;
    public string Bucket { get; set; } = "";
    /// <summary>The account whose identity signs, e.g. <c>shopping-api@&lt;project&gt;.iam.gserviceaccount.com</c>.</summary>
    public string ServiceAccount { get; set; } = "";
    /// <summary><c>metadata</c> (Cloud Run), or for local development only <c>adc-file</c> / <c>token-file</c>.</summary>
    public string Credentials { get; set; } = CredentialsMetadata;
    /// <summary>Path of the ADC file inside the container (adc-file only).</summary>
    public string AdcFile { get; set; } = "";
    /// <summary>Path of the access-token file inside the container (token-file only).</summary>
    public string TokenFile { get; set; } = "";
    /// <summary>How long a signed URL is valid. A URL is reused for the first three quarters of that time.</summary>
    public int UrlLifetimeMinutes { get; set; } = 60;
    public int TimeoutSeconds { get; set; } = 10;
    public int MaxParallelSignatures { get; set; } = 8;
}
