using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Shopping.Infrastructure.Images;

/// <summary>An OAuth access token for calling Google APIs (here: IAM Credentials). Values are never logged.</summary>
public interface IGoogleAccessTokenSource
{
    Task<string> GetAsync(CancellationToken ct);

    /// <summary>A user login's quota project (sent as <c>x-goog-user-project</c>); null on Cloud Run.</summary>
    string? QuotaProject { get; }
}

/// <summary>
/// <c>metadata</c>: the Cloud Run metadata server (the service's own account). <c>adc-file</c>: a gcloud ADC file of type
/// <c>authorized_user</c>, refreshed at the Google token endpoint. Service-account key files are refused: the project
/// uses no keys. Cached until five minutes before expiry.
/// </summary>
public sealed class GoogleAccessTokenSource(HttpClient http, ImageSigningOptions options, TimeProvider clock) : IGoogleAccessTokenSource
{
    private const string MetadataUrl = "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public string? QuotaProject { get; private set; }

    public async Task<string> GetAsync(CancellationToken ct)
    {
        if (options.Credentials == ImageSigningOptions.CredentialsTokenFile)
        {
            var fromFile = (await File.ReadAllTextAsync(options.TokenFile, ct)).Trim();
            return fromFile.Length > 0 ? fromFile : throw new ImageSigningException("The access-token file is empty: run scripts/images-dev-token.ps1.");
        }
        if (_token is not null && clock.GetUtcNow() < _expires) return _token;
        await _gate.WaitAsync(ct);
        try
        {
            if (_token is not null && clock.GetUtcNow() < _expires) return _token;
            var token = options.Credentials == ImageSigningOptions.CredentialsAdcFile ? await FromAdcFileAsync(ct) : await FromMetadataAsync(ct);
            if (string.IsNullOrEmpty(token.AccessToken)) throw new ImageSigningException("The token response had no access_token.");
            _token = token.AccessToken;
            _expires = clock.GetUtcNow() + TimeSpan.FromSeconds(Math.Max(0, token.ExpiresIn)) - Margin;
            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<TokenResponse> FromMetadataAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, MetadataUrl);
        request.Headers.Add("Metadata-Flavor", "Google");
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw new ImageSigningException($"Metadata token request failed: {(int)response.StatusCode}.");
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(ct))!;
    }

    private async Task<TokenResponse> FromAdcFileAsync(CancellationToken ct)
    {
        AdcFile? file;
        await using (var stream = File.OpenRead(options.AdcFile))
            file = await JsonSerializer.DeserializeAsync<AdcFile>(stream, cancellationToken: ct);
        if (file?.Type != "authorized_user")
            throw new ImageSigningException("The ADC file must be a gcloud user login (authorized_user); key files are not used.");
        QuotaProject = string.IsNullOrWhiteSpace(file.QuotaProjectId) ? null : file.QuotaProjectId;
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = file.ClientId ?? "",
            ["client_secret"] = file.ClientSecret ?? "",
            ["refresh_token"] = file.RefreshToken ?? "",
        });
        using var response = await http.PostAsync(TokenEndpoint, form, ct);
        if (!response.IsSuccessStatusCode)
            throw new ImageSigningException($"Token refresh failed: {(int)response.StatusCode}. Run 'gcloud auth application-default login' again.");
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(ct))!;
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record AdcFile(
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("client_id")] string? ClientId,
        [property: JsonPropertyName("client_secret")] string? ClientSecret,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("quota_project_id")] string? QuotaProjectId);
}

public sealed class ImageSigningException(string message) : Exception(message);
