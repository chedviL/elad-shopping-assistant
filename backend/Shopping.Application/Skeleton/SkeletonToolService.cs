using Shopping.Application.Abstractions;
using Shopping.Application.Common;
using Shopping.Domain.Skeleton;

namespace Shopping.Application.Skeleton;

/// <summary>
/// TEMPORARY test tools that Python calls back into. Every input is re-validated here:
/// the caller is an authenticated service, but the arguments may originate from an LLM.
/// </summary>
public sealed class SkeletonToolService(ISkeletonItemRepository repository, TimeProvider clock)
{
    public const int MaxNearestLimit = 10;
    private const int MaxSkuLength = 32;
    private const int MaxModelLength = 100;

    public async Task<SkuLookupResult> LookupSkuAsync(LookupSkuRequest request, CancellationToken ct)
    {
        var sku = (request.Sku ?? string.Empty).Trim().ToUpperInvariant();
        if (sku.Length is 0 or > MaxSkuLength)
            throw new RequestValidationException("invalid_sku", $"SKU must be 1..{MaxSkuLength} characters.");

        var item = await repository.FindBySkuAsync(sku, ct);
        return item is null
            ? new SkuLookupResult("not_found", null)
            : new SkuLookupResult("found", ToFacts(item));
    }

    public async Task<NearestResult> FindNearestAsync(NearestRequest request, CancellationToken ct)
    {
        ValidateVector(request.Embedding);
        var model = ValidateModel(request.Model);
        if (request.Limit is < 1 or > MaxNearestLimit)
            throw new RequestValidationException("invalid_limit", $"Limit must be 1..{MaxNearestLimit}.");

        var items = await repository.FindNearestAsync(request.Embedding, model, request.Limit, ct);
        return new NearestResult(model, SkeletonItem.EmbeddingDimensions, items);
    }

    public async Task<IndexDocumentsResult> ListDocumentsForIndexingAsync(string model, CancellationToken ct)
    {
        var items = await repository.ListNeedingEmbeddingAsync(ValidateModel(model), ct);
        return new IndexDocumentsResult(
            SkeletonItem.EmbeddingDimensions,
            items.Select(i => new IndexDocument(i.Id, i.SearchDocument)).ToList());
    }

    public async Task SaveEmbeddingAsync(long id, SaveEmbeddingRequest request, CancellationToken ct)
    {
        ValidateVector(request.Embedding);
        var model = ValidateModel(request.Model);

        var item = await repository.FindByIdAsync(id, ct)
            ?? throw new RequestValidationException("not_found", $"Skeleton item {id} does not exist.");

        item.SetEmbedding(request.Embedding, model, clock.GetUtcNow());
        await repository.SaveChangesAsync(ct);
    }

    private static SkuFacts ToFacts(SkeletonItem item) =>
        new(item.Id, item.Sku, item.NameHe, item.Price, "ILS", item.StockQuantity, item.IsInStock);

    private static void ValidateVector(float[]? vector)
    {
        if (vector is null || vector.Length != SkeletonItem.EmbeddingDimensions)
            throw new RequestValidationException(
                "invalid_dimensions", $"Embedding must have exactly {SkeletonItem.EmbeddingDimensions} values.");
        if (vector.Any(v => !float.IsFinite(v)))
            throw new RequestValidationException("invalid_vector", "Embedding contains NaN or infinite values.");
        if (vector.All(v => v == 0f))
            throw new RequestValidationException("invalid_vector", "A zero vector has no cosine direction.");
    }

    private static string ValidateModel(string? model)
    {
        var trimmed = (model ?? string.Empty).Trim();
        if (trimmed.Length is 0 or > MaxModelLength)
            throw new RequestValidationException("invalid_model", "Embedding model name is required.");
        return trimmed;
    }
}
