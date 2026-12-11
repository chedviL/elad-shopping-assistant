using Shopping.Application.Common;
using Shopping.Domain.Common;

namespace Shopping.Application.Search;

/// <summary>A document to embed. The hash and builder version must be echoed back with the vector (compare-and-set).</summary>
public sealed record IndexDocument(long ProductId, string ProductSlug, string Text, string ContentHash, string BuilderVersion);

public sealed record IndexDocumentList(string Space, string BuilderVersion, int Remaining, IReadOnlyList<IndexDocument> Documents);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record IndexEmbeddingRequest(string ContentHash, string BuilderVersion, string Model, int Dimensions, string Profile, float[] Embedding);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record IndexFailureRequest(string ContentHash, string BuilderVersion, string Reason);

/// <summary>
/// Index coverage for the configured space (spec §11.4). Counts are over ACTIVE products (inactive products are never
/// retrievable anyway). <c>Ready</c> = a vector of this space for the current content and builder version.
/// </summary>
public sealed record IndexCoverage(
    string Space,
    string BuilderVersion,
    int ActiveProducts,
    int Documents,
    int Ready,
    int Pending,
    int Failed,
    int ReadyInOtherSpace,
    int StaleBuilder,
    bool Complete);

/// <summary>Read-only queries over the search documents (writes go through <see cref="SearchDocumentService"/>).</summary>
public interface ISearchIndexQueries
{
    /// <summary>Documents of active products, current builder version, without a ready vector of <paramref name="space"/>.</summary>
    Task<(int Remaining, IReadOnlyList<IndexDocument> Page)> ListPendingAsync(string space, string builderVersion, int limit, bool includeFailed, CancellationToken ct);

    Task<IndexCoverage> CoverageAsync(string space, string builderVersion, CancellationToken ct);
}

/// <summary>
/// The indexing side of semantic search (spec §11.1): .NET lists what needs a vector, Python computes it with the embedding
/// provider, .NET stores it only if it was computed in the configured space for the CURRENT content (stale → rejected).
/// Indexing runs as an explicit job, never inside a chat request.
/// </summary>
public sealed class SearchIndexService(SearchDocumentService documents, ISearchIndexQueries queries, EmbeddingSpaceOptions space)
{
    public const int MaxPageSize = 100;

    public async Task<IndexDocumentList> ListPendingAsync(string? model, int? dimensions, string? profile, int limit, bool includeFailed, CancellationToken ct)
    {
        space.Require(model, dimensions ?? 0, profile);
        if (limit is < 1 or > MaxPageSize) throw new RequestValidationException("invalid_limit", $"limit must be 1..{MaxPageSize}.");
        var (remaining, page) = await queries.ListPendingAsync(space.Id, SearchDocumentBuilder.Version, limit, includeFailed, ct);
        return new IndexDocumentList(space.Id, SearchDocumentBuilder.Version, remaining, page);
    }

    public async Task SaveAsync(long productId, IndexEmbeddingRequest request, CancellationToken ct)
    {
        space.Require(request.Model, request.Dimensions, request.Profile);
        await StaleAsConflict(() => documents.SaveEmbeddingAsync(
            new SaveDocumentEmbedding(productId, request.ContentHash, request.BuilderVersion, space.Id, request.Embedding), ct));
    }

    public async Task MarkFailedAsync(long productId, IndexFailureRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 60)
            throw new RequestValidationException("invalid_reason", "reason is a short provider-neutral code (at most 60 characters).");
        await StaleAsConflict(() => documents.MarkFailedAsync(productId, request.ContentHash, request.BuilderVersion, ct));
    }

    public Task<IndexCoverage> CoverageAsync(CancellationToken ct) => queries.CoverageAsync(space.Id, SearchDocumentBuilder.Version, ct);

    /// <summary>A stale result is a normal race (the product changed while it was embedded): 409, not bad input. Missing → 404-like 409.</summary>
    private static async Task StaleAsConflict(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (DomainRuleException ex) when (ex.Code is "stale_index_result" or "document_not_found")
        {
            throw new ConflictException(ex.Code, ex.Message, ex);
        }
    }
}
