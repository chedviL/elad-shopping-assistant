using Shopping.Application.Skeleton;
using Shopping.Domain.Skeleton;

namespace Shopping.Application.Abstractions;

/// <summary>Data access for the temporary skeleton items. Implemented in Infrastructure (EF Core + raw pgvector SQL).</summary>
public interface ISkeletonItemRepository
{
    Task<SkeletonItem?> FindBySkuAsync(string sku, CancellationToken ct);
    Task<SkeletonItem?> FindByIdAsync(long id, CancellationToken ct);

    /// <summary>Items with no embedding, or an embedding from a different model than <paramref name="model"/>.</summary>
    Task<IReadOnlyList<SkeletonItem>> ListNeedingEmbeddingAsync(string model, CancellationToken ct);

    /// <summary>Exact cosine-distance ranking, only over vectors produced by the same model.</summary>
    Task<IReadOnlyList<NearestItem>> FindNearestAsync(float[] queryVector, string model, int limit, CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);
}
