using Shopping.Application.Skeleton;

namespace Shopping.Application.Abstractions;

/// <summary>.NET → Python calls. .NET never talks to model providers directly; Python does.</summary>
public interface IAiServiceClient
{
    Task<AiServiceStatus> GetStatusAsync(string correlationId, CancellationToken ct);
    Task<AiSkeletonRunResult> RunSkeletonAsync(string message, string correlationId, CancellationToken ct);
    Task<AiSkeletonIndexResult> IndexSkeletonDocumentsAsync(string correlationId, CancellationToken ct);
}
