using Shopping.Domain.Common;

namespace Shopping.Domain.Search;

public enum IndexStatus
{
    Pending,
    Ready,
    Failed,
}

/// <summary>
/// Derived, rebuildable semantic representation of one product (the catalog stays the source of truth).
///
/// Lifecycle:
///   pending  → text/hash are current, no embedding yet (or the previous one was discarded).
///   ready    → embedding computed FROM the current hash and builder version.
///   failed   → the indexer reported a failure for the current hash; retried later.
/// Any change of text or builder version discards the embedding and returns to pending, so a stale
/// vector is never exposed as ready. An embedding is accepted only if it was computed for the
/// exact hash + builder version that are current when it is saved.
/// </summary>
public sealed class ProductSearchDocument
{
    /// <summary>Verified in Phase 1 with gemini-embedding-2. Changing it requires a migration and a full re-index.</summary>
    public const int EmbeddingDimensions = 768;

    public const int ModelMaxLength = 100;
    public const int BuilderVersionMaxLength = 40;

    public long ProductId { get; private set; }
    public string DocumentText { get; private set; } = string.Empty;
    public string ContentHash { get; private set; } = string.Empty;
    public float[]? Embedding { get; private set; }
    public string? EmbeddingModel { get; private set; }
    public string BuilderVersion { get; private set; } = string.Empty;
    public DateTimeOffset? EmbeddedAt { get; private set; }
    public IndexStatus IndexStatus { get; private set; }

    private ProductSearchDocument() { } // EF Core

    public ProductSearchDocument(long productId, string documentText, string contentHash, string builderVersion)
    {
        if (productId <= 0) throw new DomainRuleException("invalid_product", "A search document needs a saved product.");
        ProductId = productId;
        SetContent(documentText, contentHash, builderVersion);
    }

    /// <summary>Updates the content. Returns true when it changed (and the embedding was invalidated).</summary>
    public bool Refresh(string documentText, string contentHash, string builderVersion)
    {
        if (ContentHash == contentHash && BuilderVersion == builderVersion && DocumentText == documentText) return false;
        SetContent(documentText, contentHash, builderVersion);
        return true;
    }

    /// <summary>
    /// Stores an embedding computed by the indexer. Rejected (code <c>stale_index_result</c>) when the
    /// document changed while the embedding was being generated.
    /// </summary>
    public void AttachEmbedding(float[] vector, string model, string expectedContentHash, string expectedBuilderVersion, DateTimeOffset now)
    {
        EnsureCurrent(expectedContentHash, expectedBuilderVersion);
        EmbeddingRules.Validate(vector);
        var trimmedModel = (model ?? string.Empty).Trim();
        if (trimmedModel.Length is 0 or > ModelMaxLength)
            throw new DomainRuleException("invalid_model", "Embedding model name is required.");

        Embedding = vector.ToArray();
        EmbeddingModel = trimmedModel;
        EmbeddedAt = now;
        IndexStatus = IndexStatus.Ready;
    }

    /// <summary>Records that indexing the current content failed (only if it is still current).</summary>
    public void MarkFailed(string expectedContentHash, string expectedBuilderVersion)
    {
        EnsureCurrent(expectedContentHash, expectedBuilderVersion);
        ClearEmbedding();
        IndexStatus = IndexStatus.Failed;
    }

    /// <summary>Usable for semantic retrieval with <paramref name="model"/> under the current builder version.</summary>
    public bool IsRetrievableWith(string model, string currentBuilderVersion) =>
        IndexStatus == IndexStatus.Ready && EmbeddingModel == model && BuilderVersion == currentBuilderVersion;

    private void EnsureCurrent(string expectedContentHash, string expectedBuilderVersion)
    {
        if (ContentHash != expectedContentHash || BuilderVersion != expectedBuilderVersion)
            throw new DomainRuleException("stale_index_result",
                "The document changed while it was being indexed; the result was discarded.");
    }

    private void SetContent(string documentText, string contentHash, string builderVersion)
    {
        if (string.IsNullOrWhiteSpace(documentText))
            throw new DomainRuleException("invalid_document", "Document text is required.");
        if (contentHash is not { Length: 64 } || !contentHash.All(char.IsAsciiHexDigitLower))
            throw new DomainRuleException("invalid_document", "Content hash must be a lowercase SHA-256 hex string.");
        if (string.IsNullOrWhiteSpace(builderVersion) || builderVersion.Length > BuilderVersionMaxLength)
            throw new DomainRuleException("invalid_document", "Builder version is required.");

        DocumentText = documentText;
        ContentHash = contentHash;
        BuilderVersion = builderVersion;
        ClearEmbedding();
        IndexStatus = IndexStatus.Pending;
    }

    private void ClearEmbedding()
    {
        Embedding = null;
        EmbeddingModel = null;
        EmbeddedAt = null;
    }
}

public static class EmbeddingRules
{
    /// <summary>Exact dimension, finite values, non-zero norm (a zero vector has no cosine direction).</summary>
    public static void Validate(float[]? vector)
    {
        if (vector is null || vector.Length != ProductSearchDocument.EmbeddingDimensions)
            throw new DomainRuleException("invalid_dimensions",
                $"Embedding must have exactly {ProductSearchDocument.EmbeddingDimensions} values.");
        if (vector.Any(v => !float.IsFinite(v)))
            throw new DomainRuleException("invalid_vector", "Embedding contains NaN or infinite values.");
        if (vector.All(v => v == 0f))
            throw new DomainRuleException("invalid_vector", "A zero vector has no cosine direction.");
    }
}
