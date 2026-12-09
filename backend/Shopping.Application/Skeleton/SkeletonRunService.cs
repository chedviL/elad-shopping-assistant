using Shopping.Application.Abstractions;
using Shopping.Application.Common;

namespace Shopping.Application.Skeleton;

/// <summary>
/// TEMPORARY use case behind the diagnostics page: forwards a user message to the Python
/// orchestrator, which calls the LLM and then calls back into the .NET test tools.
/// </summary>
public sealed class SkeletonRunService(IAiServiceClient aiServiceClient)
{
    public const int MaxMessageLength = 2000;

    public Task<AiSkeletonRunResult> RunAsync(string? message, string correlationId, CancellationToken ct)
    {
        var text = (message ?? string.Empty).Trim();
        if (text.Length is 0 or > MaxMessageLength)
            throw new RequestValidationException("invalid_message", $"Message must be 1..{MaxMessageLength} characters.");

        return aiServiceClient.RunSkeletonAsync(text, correlationId, ct);
    }

    public Task<AiSkeletonIndexResult> IndexAsync(string correlationId, CancellationToken ct) =>
        aiServiceClient.IndexSkeletonDocumentsAsync(correlationId, ct);
}
