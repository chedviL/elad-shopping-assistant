using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Shopping.Application.Conversations;

namespace Shopping.Infrastructure.Images;

/// <summary>
/// Signs V4 GET URLs for the private bucket through IAM Credentials <c>signBlob</c>, as <see cref="ImageSigningOptions.ServiceAccount"/>.
/// Each signature is a network call, so URLs are cached per key and reused for the first three quarters of their lifetime
/// (the browser always gets at least a quarter of it). A key that fails to sign yields null (placeholder) and is not
/// retried for a minute, so a missing permission does not turn every page view into a burst of failing calls.
/// </summary>
public sealed class GcsImageUrlSigner(
    HttpClient http, IGoogleAccessTokenSource tokens, ImageSigningOptions options, TimeProvider clock, ILogger<GcsImageUrlSigner> log)
    : IImageUrlSigner
{
    public const string HttpClientName = "gcs-image-signing";
    private static readonly TimeSpan FailureBackoff = TimeSpan.FromMinutes(1);
    private const int PruneAbove = 5_000;
    private readonly ConcurrentDictionary<string, Entry> _cache = new(StringComparer.Ordinal);
    private TimeSpan Lifetime => TimeSpan.FromMinutes(options.UrlLifetimeMinutes);

    /// <summary>Url null = the last attempt failed. ValidUntil: when the URL itself expires (or the back-off ends).</summary>
    private sealed record Entry(string? Url, DateTimeOffset ReuseUntil, DateTimeOffset ValidUntil);

    public async Task PrepareAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var missing = storageKeys.Where(k => !string.IsNullOrEmpty(k))
            .Where(k => !_cache.TryGetValue(k, out var e) || e.ReuseUntil <= now).Distinct(StringComparer.Ordinal).ToList();
        if (missing.Count == 0) return;
        if (_cache.Count > PruneAbove)
            foreach (var (key, entry) in _cache)
                if (entry.ValidUntil <= now) _cache.TryRemove(key, out _);

        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.MaxParallelSignatures), CancellationToken = ct };
        await Parallel.ForEachAsync(missing, parallel, async (key, token) =>
        {
            var signedAt = clock.GetUtcNow();
            try
            {
                var url = await SignOneAsync(key, signedAt, token);
                _cache[key] = new Entry(url, signedAt + Lifetime * 0.75, signedAt + Lifetime - TimeSpan.FromMinutes(1));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
            {
                _cache[key] = new Entry(null, signedAt + FailureBackoff, signedAt + FailureBackoff);
                log.LogWarning("Image URL signing failed for {StorageKey}: {Reason}", key, ex is ImageSigningException or HttpRequestException ? ex.Message : ex.GetType().Name);
            }
        });
    }

    public string? Sign(string storageKey) =>
        _cache.TryGetValue(storageKey, out var e) && e.Url is not null && clock.GetUtcNow() < e.ValidUntil ? e.Url : null;

    private async Task<string> SignOneAsync(string key, DateTimeOffset now, CancellationToken ct)
    {
        var request = GcsV4Signing.Build(options.Bucket, key, options.ServiceAccount, now, Lifetime);
        var accessToken = await tokens.GetAsync(ct);
        using var message = new HttpRequestMessage(HttpMethod.Post,
            $"https://iamcredentials.googleapis.com/v1/projects/-/serviceAccounts/{Uri.EscapeDataString(options.ServiceAccount)}:signBlob")
        {
            Content = JsonContent.Create(new { payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(request.StringToSign)) }),
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (tokens.QuotaProject is { } quota) message.Headers.Add("x-goog-user-project", quota);
        using var response = await http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new ImageSigningException($"signBlob returned {(int)response.StatusCode}: {(body.Length > 300 ? body[..300] : body)}");
        }
        var signed = await response.Content.ReadFromJsonAsync<SignBlobResponse>(ct);
        if (string.IsNullOrEmpty(signed?.SignedBlob)) throw new ImageSigningException("signBlob returned no signature.");
        return GcsV4Signing.Complete(request.UnsignedUrl, Convert.FromBase64String(signed.SignedBlob));
    }

    private sealed record SignBlobResponse([property: JsonPropertyName("signedBlob")] string? SignedBlob);
}
