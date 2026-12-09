using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;
using Shopping.Domain.Search;

namespace Shopping.Application.Search;

/// <summary>A document the indexer should embed. The hash + builder version must be echoed back when saving.</summary>
public sealed record PendingDocument(long ProductId, string Text, string ContentHash, string BuilderVersion);

public sealed record SaveDocumentEmbedding(long ProductId, string ContentHash, string BuilderVersion, string Model, float[] Embedding);

/// <summary>
/// Search-document lifecycle: refresh (inside catalog transactions), listing for the indexer, and the
/// guarded write-back of embeddings. The embedding itself is computed by the Python service (Phase 3
/// wires the HTTP path); .NET owns persistence and every consistency check.
/// </summary>
public sealed class SearchDocumentService(ICatalogStore store, TimeProvider clock)
{
    public const int MaxListLimit = 100;

    /// <summary>
    /// Rebuilds the documents of <paramref name="products"/> from the current snapshot. Must be called in
    /// the same unit of work as the catalog change, so a changed product is pending in the same commit.
    /// Unchanged content (e.g. after a price/stock change) leaves the document — and its embedding — untouched.
    /// </summary>
    public async Task RefreshAsync(IReadOnlyCollection<Product> products, CatalogSnapshot snapshot, CancellationToken ct)
    {
        if (products.Count == 0) return;
        var existing = await store.FindSearchDocumentsAsync(products.Select(p => p.Id).ToList(), ct);
        foreach (var product in products)
        {
            var (text, hash) = SearchDocumentBuilder.Build(product, snapshot);
            if (existing.TryGetValue(product.Id, out var document))
                document.Refresh(text, hash, SearchDocumentBuilder.Version);
            else
                store.Add(new ProductSearchDocument(product.Id, text, hash, SearchDocumentBuilder.Version));
        }
    }

    /// <summary>Rebuilds every document (e.g. after a builder version bump). Returns the number of products processed.</summary>
    public async Task<int> RebuildAllAsync(CancellationToken ct)
    {
        var count = 0;
        await store.InTransactionAsync(async tx =>
        {
            var snapshot = await store.LoadSnapshotAsync(tx);
            var products = await store.ListAllProductsAsync(tx);
            await RefreshAsync(products, snapshot, tx);
            await store.SaveChangesAsync(tx);
            count = products.Count;
        }, ct);
        return count;
    }

    public async Task<IReadOnlyList<PendingDocument>> ListForEmbeddingAsync(string model, int limit, CancellationToken ct)
    {
        var trimmed = (model ?? string.Empty).Trim();
        if (trimmed.Length is 0 or > ProductSearchDocument.ModelMaxLength)
            throw new RequestValidationException("invalid_model", "Embedding model name is required.");
        if (limit is < 1 or > MaxListLimit)
            throw new RequestValidationException("invalid_limit", $"Limit must be 1..{MaxListLimit}.");

        var documents = await store.ListDocumentsNeedingEmbeddingAsync(trimmed, SearchDocumentBuilder.Version, limit, ct);
        return documents.Select(d => new PendingDocument(d.ProductId, d.DocumentText, d.ContentHash, d.BuilderVersion)).ToList();
    }

    /// <summary>
    /// Stores an embedding only if it was computed for the document's CURRENT hash and builder version.
    /// Two layers: the domain check (document already changed) and an optimistic-concurrency check in
    /// the UPDATE itself (document changed between our read and our write). Either way: stale_index_result.
    /// </summary>
    public async Task SaveEmbeddingAsync(SaveDocumentEmbedding request, CancellationToken ct)
    {
        var document = await store.FindSearchDocumentAsync(request.ProductId, ct)
            ?? throw new DomainRuleException("document_not_found", $"No search document for product {request.ProductId}.");

        document.AttachEmbedding(request.Embedding, request.Model, request.ContentHash, request.BuilderVersion, clock.GetUtcNow());
        await SaveGuardedAsync(ct);
    }

    public async Task MarkFailedAsync(long productId, string contentHash, string builderVersion, CancellationToken ct)
    {
        var document = await store.FindSearchDocumentAsync(productId, ct)
            ?? throw new DomainRuleException("document_not_found", $"No search document for product {productId}.");
        document.MarkFailed(contentHash, builderVersion);
        await SaveGuardedAsync(ct);
    }

    private async Task SaveGuardedAsync(CancellationToken ct)
    {
        try
        {
            await store.SaveChangesAsync(ct);
        }
        catch (ConflictException ex) when (ex.Code == "concurrent_update")
        {
            throw new DomainRuleException("stale_index_result",
                "The document changed while it was being indexed; the result was discarded.");
        }
    }
}
