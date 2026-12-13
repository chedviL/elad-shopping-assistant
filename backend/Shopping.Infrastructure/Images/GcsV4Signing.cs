using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Shopping.Infrastructure.Images;

/// <summary>
/// The V4 signing process of Cloud Storage for one GET URL (GOOG4-RSA-SHA256, path style, only the host header signed).
/// Pure and deterministic: the RSA signature itself is made elsewhere (IAM signBlob) over <see cref="Request.StringToSign"/>.
/// </summary>
public static class GcsV4Signing
{
    public const string Host = "storage.googleapis.com";
    public const string Algorithm = "GOOG4-RSA-SHA256";
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromDays(7);

    public sealed record Request(string CanonicalRequest, string StringToSign, string UnsignedUrl);

    public static Request Build(string bucket, string objectKey, string serviceAccount, DateTimeOffset now, TimeSpan lifetime)
    {
        if (lifetime <= TimeSpan.Zero || lifetime > MaxLifetime)
            throw new ArgumentOutOfRangeException(nameof(lifetime), "A V4 signed URL lives 1 second to 7 days.");
        var timestamp = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var scope = $"{timestamp[..8]}/auto/storage/goog4_request";
        var path = "/" + bucket + "/" + string.Join('/', objectKey.Split('/').Select(Encode));
        var query = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["X-Goog-Algorithm"] = Algorithm,
            ["X-Goog-Credential"] = $"{serviceAccount}/{scope}",
            ["X-Goog-Date"] = timestamp,
            ["X-Goog-Expires"] = ((long)lifetime.TotalSeconds).ToString(CultureInfo.InvariantCulture),
            ["X-Goog-SignedHeaders"] = "host",
        };
        var canonicalQuery = string.Join('&', query.Select(kv => Encode(kv.Key) + "=" + Encode(kv.Value)));
        var canonicalRequest = $"GET\n{path}\n{canonicalQuery}\nhost:{Host}\n\nhost\nUNSIGNED-PAYLOAD";
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)));
        var stringToSign = $"{Algorithm}\n{timestamp}\n{scope}\n{hash}";
        return new Request(canonicalRequest, stringToSign, $"https://{Host}{path}?{canonicalQuery}");
    }

    /// <summary>The final URL: the RSA-SHA256 signature of the string to sign, in lowercase hex.</summary>
    public static string Complete(string unsignedUrl, byte[] signature) =>
        unsignedUrl + "&X-Goog-Signature=" + Convert.ToHexStringLower(signature);

    /// <summary>RFC 3986 percent-encoding: only A–Z a–z 0–9 - . _ ~ stay as they are.</summary>
    public static string Encode(string value) => Uri.EscapeDataString(value);
}
