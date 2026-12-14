using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Shopping.Tests.Integration.Infrastructure;

/// <summary>A throwaway self-signed certificate (what Secret Manager holds in GCP), as base64 PFX with its private key.</summary>
public static class TestCertificates
{
    private static readonly Lazy<string> Pfx = new(() =>
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=forma-dataprotection-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        return Convert.ToBase64String(cert.Export(X509ContentType.Pfx));
    });

    public static string DataProtectionPfxBase64() => Pfx.Value;
}
