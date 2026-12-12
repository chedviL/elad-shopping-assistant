using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Shopping.Application.Abstractions;
using Shopping.Application.Common;
using Shopping.Application.Conversations;
using Shopping.Application.Skeleton;

namespace Shopping.Infrastructure.AiService;

public sealed class AiServiceOptions
{
    public const string SectionName = "AiService";

    /// <summary>Base URL of the Python service, e.g. http://ai-service:8000 in Docker Compose.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>LOCAL DEV ONLY: bearer token .NET presents to Python. In GCP this becomes a Google-signed ID token.</summary>
    public string ServiceToken { get; set; } = string.Empty;

    /// <summary>Upper bound for a whole orchestration call (LLM calls + tool callbacks).</summary>
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>"static" (local dev: <see cref="ServiceToken"/>) or "google" (GCP: Google-signed ID token for <see cref="Audience"/>).</summary>
    public string AuthMode { get; set; } = "static";

    /// <summary>google mode: the AI service's URL, the audience of the ID token.</summary>
    public string Audience { get; set; } = string.Empty;
}

/// <summary>Typed HttpClient (created by IHttpClientFactory) for .NET → Python calls.</summary>
internal sealed class AiServiceClient(HttpClient http, ILogger<AiServiceClient> logger) : IAiServiceClient
{
    private const string Dependency = "ai_service"; // public error code: ai_service_unavailable (snake_case like all codes)
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(5);

    public async Task<AiServiceStatus> GetStatusAsync(string correlationId, CancellationToken ct)
    {
        // The status page must answer quickly even if Python hangs.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(StatusTimeout);
        return await SendAsync<AiServiceStatus>(HttpMethod.Get, "internal/status", null, correlationId, cts.Token, ct);
    }

    public Task<AiSkeletonRunResult> RunSkeletonAsync(string message, string correlationId, CancellationToken ct) =>
        SendAsync<AiSkeletonRunResult>(HttpMethod.Post, "internal/skeleton/run", new { message }, correlationId, ct, ct);

    public Task<AiSkeletonIndexResult> IndexSkeletonDocumentsAsync(string correlationId, CancellationToken ct) =>
        SendAsync<AiSkeletonIndexResult>(HttpMethod.Post, "internal/skeleton/index", new { }, correlationId, ct, ct);

    public Task<AiChatResponse> ChatAsync(AiChatRequest request, string correlationId, CancellationToken ct) =>
        SendAsync<AiChatResponse>(HttpMethod.Post, "internal/ai/chat", request, correlationId, ct, ct);

    private async Task<T> SendAsync<T>(
        HttpMethod method, string path, object? body, string correlationId,
        CancellationToken requestToken, CancellationToken callerToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Correlation-Id", correlationId);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);

        try
        {
            using var response = await http.SendAsync(request, requestToken);
            if (!response.IsSuccessStatusCode)
            {
                // The upstream code (e.g. llm_quota_exceeded) is logged for diagnosis; the public response
                // stays a generic 503 so provider details are never exposed to the browser.
                var upstreamCode = await ReadProblemCodeAsync(response, callerToken);
                logger.LogWarning("AI service {Path} returned {StatusCode} code {UpstreamCode} (correlation {CorrelationId})",
                    path, (int)response.StatusCode, upstreamCode, correlationId);
                throw new DependencyUnavailableException(Dependency, $"AI service returned HTTP {(int)response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, requestToken)
                   ?? throw new DependencyUnavailableException(Dependency, "AI service returned an empty body.");
        }
        catch (OperationCanceledException ex) when (!callerToken.IsCancellationRequested)
        {
            logger.LogWarning("AI service {Path} timed out (correlation {CorrelationId})", path, correlationId);
            throw new DependencyUnavailableException(Dependency, "AI service timed out.", ex);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "AI service {Path} unreachable (correlation {CorrelationId})", path, correlationId);
            throw new DependencyUnavailableException(Dependency, "AI service is unreachable.", ex);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "AI service {Path} returned an invalid contract (correlation {CorrelationId})", path, correlationId);
            throw new DependencyUnavailableException(Dependency, "AI service response did not match the contract.", ex);
        }
    }

    /// <summary>Best effort: the machine code from a problem+json body, or "none". Never throws.</summary>
    private static async Task<string> ReadProblemCodeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String
                ? code.GetString() ?? "none"
                : "none";
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or InvalidOperationException)
        {
            return "none";
        }
    }
}
