using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Shopping.Infrastructure.Images;

namespace Shopping.Tests.Unit.Images;

/// <summary>
/// V4 signed URLs for the private bucket (docs/IMAGES.md), without a network: IAM signBlob is replaced by a handler that
/// signs with a local RSA key, so the URL's signature can be verified against the public key.
/// </summary>
public sealed class GcsImageUrlSignerTests
{
    private const string Bucket = "shopping-product-images-517221";
    private const string Account = "shopping-api@shopping-assistant-517221.iam.gserviceaccount.com";
    private const string Key = "catalog/products/stride-lab-sneaker/01-three_quarter-navy.webp";
    private static readonly DateTimeOffset T0 = new(2026, 12, 13, 9, 5, 7, TimeSpan.Zero);
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public void The_canonical_request_follows_the_V4_process()
    {
        var request = GcsV4Signing.Build(Bucket, Key, Account, T0, TimeSpan.FromHours(1));

        const string query = "X-Goog-Algorithm=GOOG4-RSA-SHA256"
            + "&X-Goog-Credential=shopping-api%40shopping-assistant-517221.iam.gserviceaccount.com%2F20261213%2Fauto%2Fstorage%2Fgoog4_request"
            + "&X-Goog-Date=20261213T090507Z&X-Goog-Expires=3600&X-Goog-SignedHeaders=host";
        Assert.Equal($"GET\n/{Bucket}/{Key}\n{query}\nhost:storage.googleapis.com\n\nhost\nUNSIGNED-PAYLOAD", request.CanonicalRequest);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(request.CanonicalRequest)));
        Assert.Equal($"GOOG4-RSA-SHA256\n20261213T090507Z\n20261213/auto/storage/goog4_request\n{hash}", request.StringToSign);
        Assert.Equal($"https://storage.googleapis.com/{Bucket}/{Key}?{query}", request.UnsignedUrl);
    }

    [Fact]
    public void Object_names_are_encoded_per_segment_and_the_lifetime_is_bounded()
    {
        var request = GcsV4Signing.Build(Bucket, "a b/c+d(1).webp", Account, T0, TimeSpan.FromMinutes(15));
        Assert.StartsWith($"https://storage.googleapis.com/{Bucket}/a%20b/c%2Bd%281%29.webp?", request.UnsignedUrl);
        Assert.Contains("X-Goog-Expires=900", request.UnsignedUrl);
        Assert.Throws<ArgumentOutOfRangeException>(() => GcsV4Signing.Build(Bucket, Key, Account, T0, TimeSpan.FromDays(8)));
    }

    [Fact]
    public async Task The_url_carries_a_signature_that_verifies_over_the_string_to_sign()
    {
        using var rsa = RSA.Create(2048);
        var iam = new FakeIam(rsa);
        var signer = Signer(iam, new ManualClock(T0));

        await signer.PrepareAsync([Key], Ct);
        var url = signer.Sign(Key);

        Assert.NotNull(url);
        var (unsigned, hex) = (url![..url.IndexOf("&X-Goog-Signature=", StringComparison.Ordinal)], url[(url.LastIndexOf('=') + 1)..]);
        var expected = GcsV4Signing.Build(Bucket, Key, Account, T0, TimeSpan.FromMinutes(60));
        Assert.Equal(expected.UnsignedUrl, unsigned);
        Assert.Matches("^[0-9a-f]+$", hex);
        Assert.True(rsa.VerifyData(Encoding.UTF8.GetBytes(expected.StringToSign), Convert.FromHexString(hex),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        var call = Assert.Single(iam.Calls);
        Assert.Null(call.QuotaProject);
        Assert.Equal($"https://iamcredentials.googleapis.com/v1/projects/-/serviceAccounts/{Uri.EscapeDataString(Account)}:signBlob", call.Url);
        Assert.Equal("Bearer test-access-token", call.Authorization);
    }

    [Fact]
    public async Task A_url_is_reused_for_three_quarters_of_its_lifetime_then_signed_again()
    {
        using var rsa = RSA.Create(2048);
        var iam = new FakeIam(rsa);
        var clock = new ManualClock(T0);
        var signer = Signer(iam, clock);

        await signer.PrepareAsync([Key, Key, "other.webp"], Ct);
        var first = signer.Sign(Key);
        clock.Now = T0.AddMinutes(44);
        await signer.PrepareAsync([Key], Ct);
        Assert.Equal(first, signer.Sign(Key));
        Assert.Equal(2, iam.Calls.Count);

        clock.Now = T0.AddMinutes(46);
        await signer.PrepareAsync([Key], Ct);
        Assert.Equal(3, iam.Calls.Count);
        Assert.NotEqual(first, signer.Sign(Key));
        Assert.Contains("X-Goog-Date=20261213T095107Z", signer.Sign(Key));
    }

    [Fact]
    public async Task A_key_that_was_not_prepared_or_failed_to_sign_has_no_url_and_failures_back_off()
    {
        using var rsa = RSA.Create(2048);
        var iam = new FakeIam(rsa) { Status = HttpStatusCode.Forbidden };
        var clock = new ManualClock(T0);
        var signer = Signer(iam, clock);

        Assert.Null(signer.Sign(Key));
        await signer.PrepareAsync([Key], Ct); // must not throw: the page shows placeholders
        Assert.Null(signer.Sign(Key));

        clock.Now = T0.AddSeconds(30);
        await signer.PrepareAsync([Key], Ct);
        Assert.Single(iam.Calls); // inside the back-off: no new call

        iam.Status = HttpStatusCode.OK;
        clock.Now = T0.AddSeconds(61);
        await signer.PrepareAsync([Key], Ct);
        Assert.Equal(2, iam.Calls.Count);
        Assert.NotNull(signer.Sign(Key));
    }

    [Fact]
    public async Task A_service_account_key_file_is_refused_only_a_user_login_is_accepted()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, """{"type":"service_account","private_key":"x"}""", Ct);
            var options = new ImageSigningOptions { Credentials = ImageSigningOptions.CredentialsAdcFile, AdcFile = file };
            var noNetwork = new HttpClient(new FakeIam(null));
            var source = new GoogleAccessTokenSource(noNetwork, options, new ManualClock(T0));
            var error = await Assert.ThrowsAsync<ImageSigningException>(() => source.GetAsync(Ct));
            Assert.Contains("authorized_user", error.Message);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task A_user_login_is_refreshed_once_and_its_quota_project_goes_with_the_iam_call()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file,
                """{"type":"authorized_user","client_id":"cid","client_secret":"cs","refresh_token":"rt","quota_project_id":"shopping-assistant-517221"}""", Ct);
            using var rsa = RSA.Create(2048);
            var iam = new FakeIam(rsa);
            var http = new HttpClient(iam);
            var clock = new ManualClock(T0);
            var options = new ImageSigningOptions
            {
                Signer = "gcs", Bucket = Bucket, ServiceAccount = Account, Credentials = ImageSigningOptions.CredentialsAdcFile, AdcFile = file,
                MaxParallelSignatures = 1,
            };
            var signer = new GcsImageUrlSigner(http, new GoogleAccessTokenSource(http, options, clock), options, clock,
                NullLogger<GcsImageUrlSigner>.Instance);

            await signer.PrepareAsync([Key, "other.webp"], Ct);

            Assert.NotNull(signer.Sign(Key));
            Assert.Equal(1, iam.Calls.Count(c => c.Url == "https://oauth2.googleapis.com/token"));
            var signs = iam.Calls.Where(c => c.Url.EndsWith(":signBlob", StringComparison.Ordinal)).ToList();
            Assert.Equal(2, signs.Count);
            Assert.All(signs, c => Assert.Equal("Bearer refreshed-token", c.Authorization));
            Assert.All(signs, c => Assert.Equal("shopping-assistant-517221", c.QuotaProject));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task A_token_file_is_read_on_every_use_so_refreshing_the_file_is_enough()
    {
        var file = Path.GetTempFileName();
        try
        {
            var options = new ImageSigningOptions { Credentials = ImageSigningOptions.CredentialsTokenFile, TokenFile = file };
            var source = new GoogleAccessTokenSource(new HttpClient(new FakeIam(null)), options, new ManualClock(T0));

            await File.WriteAllTextAsync(file, "first-token\n", Ct);
            Assert.Equal("first-token", await source.GetAsync(Ct));
            await File.WriteAllTextAsync(file, "second-token", Ct);
            Assert.Equal("second-token", await source.GetAsync(Ct));
            Assert.Null(source.QuotaProject);

            await File.WriteAllTextAsync(file, "  ", Ct);
            await Assert.ThrowsAsync<ImageSigningException>(() => source.GetAsync(Ct));
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static GcsImageUrlSigner Signer(FakeIam iam, ManualClock clock) =>
        new(new HttpClient(iam), new StaticToken(),
            new ImageSigningOptions { Signer = "gcs", Bucket = Bucket, ServiceAccount = Account, UrlLifetimeMinutes = 60, MaxParallelSignatures = 1 },
            clock, NullLogger<GcsImageUrlSigner>.Instance);

    private sealed class StaticToken : IGoogleAccessTokenSource
    {
        public Task<string> GetAsync(CancellationToken ct) => Task.FromResult("test-access-token");
        public string? QuotaProject => null;
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>IAM Credentials signBlob, signing with a local key (RSA-SHA256, PKCS#1 v1.5, as Google does).</summary>
    private sealed class FakeIam(RSA? key) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public List<(string Url, string? Authorization, string? QuotaProject)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (key is null) throw new InvalidOperationException("No network in this test.");
            Calls.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("x-goog-user-project", out var quota) ? quota.Single() : null));
            if (request.RequestUri.Host == "oauth2.googleapis.com")
            {
                Assert.Contains("grant_type=refresh_token", await request.Content!.ReadAsStringAsync(ct));
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"access_token":"refreshed-token","expires_in":3599,"token_type":"Bearer"}"""),
                };
            }
            if (Status != HttpStatusCode.OK)
                return new HttpResponseMessage(Status) { Content = new StringContent("""{"error":{"status":"PERMISSION_DENIED"}}""") };
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var payload = Convert.FromBase64String(body.RootElement.GetProperty("payload").GetString()!);
            var signature = key.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { keyId = "k1", signedBlob = Convert.ToBase64String(signature) })),
            };
        }
    }
}
