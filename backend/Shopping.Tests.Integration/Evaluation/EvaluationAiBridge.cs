using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Shopping.Application.Abstractions;
using Shopping.Application.Common;
using Shopping.Application.Conversations;
using Shopping.Application.Skeleton;

namespace Shopping.Tests.Integration.Evaluation;

/// <summary>
/// EVALUATION ONLY. Stands in for the HTTP AiServiceClient inside the live evaluation host, so the REAL public conversations
/// API (owner cookie, server-side context, idempotency, public cards, rate limits) runs end to end while the Python chat
/// orchestrator runs in the evaluation process (with its cost meter and full trace). Direction: the harness long-polls
/// /eval/ai/next (host -> container, the port that is already published) and posts the reply to /eval/ai/reply/{id}; no
/// connection from the container to the host is needed.
///
/// Wire format and failure mapping are those of AiServiceClient: System.Text.Json Web defaults both ways; no reply, an error
/// reply or the 60 s timeout (the .NET AI timeout of the deployment) -> DependencyUnavailableException("ai_service").
/// </summary>
public sealed class EvaluationAiBridge : IAiServiceClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private sealed record Pending(string Id, string CorrelationId, string RequestJson, TaskCompletionSource<string?> Reply);

    private readonly Channel<Pending> _queue = Channel.CreateUnbounded<Pending>();
    private readonly ConcurrentDictionary<string, Pending> _waiting = new();

    public async Task<AiChatResponse> ChatAsync(AiChatRequest request, string correlationId, CancellationToken ct)
    {
        var pending = new Pending(Guid.NewGuid().ToString("N"), correlationId, JsonSerializer.Serialize(request, Json),
            new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously));
        _waiting[pending.Id] = pending;
        try
        {
            await _queue.Writer.WriteAsync(pending, ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(Timeout);
            var body = await pending.Reply.Task.WaitAsync(timeout.Token);
            if (body is null) throw new DependencyUnavailableException("ai_service", "AI service returned an error (evaluation bridge).");
            return JsonSerializer.Deserialize<AiChatResponse>(body, Json)
                   ?? throw new DependencyUnavailableException("ai_service", "AI service returned an empty body.");
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new DependencyUnavailableException("ai_service", "AI service timed out.", ex);
        }
        finally
        {
            _waiting.TryRemove(pending.Id, out _);
        }
    }

    /// <summary>The next AI request as JSON {id, correlationId, request}, or null when none arrives within <paramref name="wait"/>.</summary>
    public async Task<string?> NextAsync(TimeSpan wait, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(wait);
        try
        {
            while (true)
            {
                var pending = await _queue.Reader.ReadAsync(timeout.Token);
                if (!_waiting.ContainsKey(pending.Id)) continue; // the caller gave up (timeout) before the harness took it
                return $$"""{"id":"{{pending.Id}}","correlationId":{{JsonSerializer.Serialize(pending.CorrelationId)}},"request":{{pending.RequestJson}}}""";
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Completes a waiting request with the Python reply body (null = the AI service failed). False = unknown or expired id.</summary>
    public bool Complete(string id, string? replyJson) =>
        _waiting.TryGetValue(id, out var pending) && pending.Reply.TrySetResult(replyJson);

    public Task<AiServiceStatus> GetStatusAsync(string correlationId, CancellationToken ct) => throw new NotSupportedException();
    public Task<AiSkeletonRunResult> RunSkeletonAsync(string message, string correlationId, CancellationToken ct) => throw new NotSupportedException();
    public Task<AiSkeletonIndexResult> IndexSkeletonDocumentsAsync(string correlationId, CancellationToken ct) => throw new NotSupportedException();
}
