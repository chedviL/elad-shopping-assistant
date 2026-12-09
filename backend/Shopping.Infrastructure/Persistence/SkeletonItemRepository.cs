using Microsoft.EntityFrameworkCore;
using Pgvector;
using Shopping.Application.Abstractions;
using Shopping.Application.Skeleton;
using Shopping.Domain.Skeleton;

namespace Shopping.Infrastructure.Persistence;

internal sealed class SkeletonItemRepository(ShoppingDbContext db) : ISkeletonItemRepository
{
    public Task<SkeletonItem?> FindBySkuAsync(string sku, CancellationToken ct) =>
        db.SkeletonItems.AsNoTracking().SingleOrDefaultAsync(x => x.Sku == sku, ct);

    // Tracked: the caller may update the embedding and save.
    public Task<SkeletonItem?> FindByIdAsync(long id, CancellationToken ct) =>
        db.SkeletonItems.SingleOrDefaultAsync(x => x.Id == id, ct);

    public async Task<IReadOnlyList<SkeletonItem>> ListNeedingEmbeddingAsync(string model, CancellationToken ct) =>
        await db.SkeletonItems.AsNoTracking()
            .Where(x => x.Embedding == null || x.EmbeddingModel != model)
            .OrderBy(x => x.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<NearestItem>> FindNearestAsync(
        float[] queryVector, string model, int limit, CancellationToken ct)
    {
        // Parameterized SQL (interpolations become parameters, never string concatenation).
        // <=> is pgvector's cosine distance. Exact scan: correct for a tiny table; ANN is a later, measured decision.
        // Only vectors produced by the same embedding model are comparable.
        var query = new Vector(queryVector);
        var rows = await db.Database.SqlQuery<NearestRow>($"""
            SELECT id AS "Id", sku AS "Sku", name_he AS "NameHe",
                   (embedding <=> {query})::double precision AS "Distance"
            FROM skeleton_items
            WHERE embedding IS NOT NULL AND embedding_model = {model}
            ORDER BY "Distance", id
            LIMIT {limit}
            """).ToListAsync(ct);

        return rows.Select(r => new NearestItem(r.Id, r.Sku, r.NameHe, r.Distance)).ToList();
    }

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    private sealed class NearestRow
    {
        public long Id { get; init; }
        public string Sku { get; init; } = string.Empty;
        public string NameHe { get; init; } = string.Empty;
        public double Distance { get; init; }
    }
}
