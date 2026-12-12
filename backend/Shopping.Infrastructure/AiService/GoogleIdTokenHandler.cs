using System.Net.Http.Headers;

namespace Shopping.Infrastructure.AiService;

/// <summary>
/// GCP only (AiService:AuthMode=google): attaches a Google-signed ID token for the AI service's URL (audience), obtained
/// from the Cloud Run metadata server for this service's own service account. Cached until shortly before it expires
/// (tokens live one hour). No key material exists anywhere in configuration.
/// </summary>
internal sealed class GoogleIdTokenHandler(string audience, TimeProvider clock) : DelegatingHandler
{
    private const string MetadataUrl =
        "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/identity?audience=";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(50);
    private static readonly HttpClient Metadata = new() { Timeout = TimeSpan.FromSeconds(3) };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(ct));
        return await base.SendAsync(request, ct);
    }

    private async Task<string> TokenAsync(CancellationToken ct)
    {
        if (_token is not null && clock.GetUtcNow() < _expires) return _token;
        await _gate.WaitAsync(ct);
        try
        {
            if (_token is not null && clock.GetUtcNow() < _expires) return _token;
            using var request = new HttpRequestMessage(HttpMethod.Get, MetadataUrl + Uri.EscapeDataString(audience));
            request.Headers.Add("Metadata-Flavor", "Google");
            using var response = await Metadata.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            _token = (await response.Content.ReadAsStringAsync(ct)).Trim();
            _expires = clock.GetUtcNow() + Lifetime;
            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }
}
