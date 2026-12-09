using Microsoft.EntityFrameworkCore;
using Pgvector;
using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Application.Search;
using Shopping.Domain.Search;

namespace Shopping.Infrastructure.Persistence;

/// <summary>
/// Read-side queries. LINQ or interpolated SQL only — every value becomes a bound parameter.
/// Hierarchy walks use recursive CTEs with a CYCLE clause, so even corrupt data cannot loop.
/// </summary>
internal sealed class CatalogQueries(ShoppingDbContext db) : ICatalogQueries
{
    public const int MaxNearestLimit = 50;

    public async Task<IReadOnlyList<VisibleCategory>> ListVisibleCategoriesAsync(CancellationToken ct)
    {
        var visible = await VisibleCategoryIdsAsync(ct);
        return await db.Categories.AsNoTracking()
            .Where(c => visible.Contains(c.Id))
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.Slug)
            .Select(c => new VisibleCategory(c.Id, c.ParentId, c.Slug, c.NameHe, c.DisplayOrder))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<long>> GetVisibleSubtreeIdsAsync(string categorySlug, CancellationToken ct)
    {
        if (!await db.Categories.AnyAsync(c => c.Slug == categorySlug, ct))
            throw new RequestValidationException("unknown_category", $"Category '{categorySlug}' does not exist.");

        // visible = active categories whose ancestors are all active (walk down from active roots);
        // subtree = the requested category and its descendants, restricted to visible ones.
        return await db.Database.SqlQuery<long>($"""
            WITH RECURSIVE visible AS (
                SELECT id FROM categories WHERE parent_id IS NULL AND is_active
                UNION ALL
                SELECT c.id FROM categories c JOIN visible v ON c.parent_id = v.id WHERE c.is_active
            ) CYCLE id SET visible_cycle USING visible_path,
            subtree AS (
                SELECT c.id FROM categories c WHERE c.slug = {categorySlug} AND c.id IN (SELECT id FROM visible)
                UNION ALL
                SELECT c.id FROM categories c JOIN subtree s ON c.parent_id = s.id WHERE c.id IN (SELECT id FROM visible)
            ) CYCLE id SET subtree_cycle USING subtree_path
            SELECT id AS "Value" FROM subtree WHERE NOT subtree_cycle
            """).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ProductMatch>> FindAvailableProductsAsync(ProductQuery query, CancellationToken ct)
    {
        long? colorId = null;
        if (query.ColorCode is not null)
            colorId = await db.Colors.Where(c => c.Code == query.ColorCode).Select(c => (long?)c.Id).SingleOrDefaultAsync(ct)
                ?? throw new RequestValidationException("unknown_color", $"Color '{query.ColorCode}' does not exist.");

        List<long>? familyColorIds = null;
        if (query.ColorFamily is not null)
        {
            familyColorIds = await db.Colors.Where(c => c.ColorFamily == query.ColorFamily).Select(c => c.Id).ToListAsync(ct);
            if (familyColorIds.Count == 0)
                throw new RequestValidationException("unknown_color_family", $"Color family '{query.ColorFamily}' does not exist.");
        }

        long? sizeId = null;
        if (query.SizeSystem is not null || query.SizeLabel is not null)
        {
            if (query.SizeSystem is null || query.SizeLabel is null)
                throw new RequestValidationException("invalid_size", "A size needs both a size system and a label.");
            var label = query.SizeLabel.Trim().ToUpperInvariant();
            sizeId = await db.Sizes.Where(s => s.SizeSystem == query.SizeSystem && s.Label == label).Select(s => (long?)s.Id).SingleOrDefaultAsync(ct)
                ?? throw new RequestValidationException("unknown_size", $"Size '{label}' does not exist in '{query.SizeSystem}'.");
        }

        var visible = await VisibleCategoryIdsAsync(ct);
        var products = db.Products.AsNoTracking().Where(p => p.IsActive && visible.Contains(p.PrimaryCategoryId));
        if (query.CategorySlug is not null)
        {
            var subtree = await GetVisibleSubtreeIdsAsync(query.CategorySlug, ct);
            products = products.Where(p => subtree.Contains(p.PrimaryCategoryId)
                || p.AdditionalCategories.Any(c => subtree.Contains(c.CategoryId)));
        }
        var productIds = products.Select(p => p.Id);

        // SKU-first: every condition is a predicate on ONE variant row, so price, stock, color and size
        // can never be combined from different SKUs. A NULL size/color never equals a requested one.
        var maxPrice = query.MaxEffectivePrice;
        var inStockOnly = query.InStockOnly;
        var rows = await db.ProductVariants.AsNoTracking()
            .Where(v => productIds.Contains(v.ProductId)
                && v.IsActive
                && (!inStockOnly || v.StockQuantity > 0)
                && (colorId == null || v.ColorId == colorId)
                && (familyColorIds == null || (v.ColorId != null && familyColorIds.Contains(v.ColorId.Value)))
                && (sizeId == null || v.SizeId == sizeId)
                && (maxPrice == null || (v.SalePrice ?? v.Price) <= maxPrice))
            .Select(v => new { v.ProductId, v.Sku, EffectivePrice = v.SalePrice ?? v.Price })
            .ToListAsync(ct);

        // One result per product, however many SKUs or categories matched.
        var ids = rows.Select(r => r.ProductId).Distinct().ToList();
        var names = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.Slug, p.NameHe), ct);

        return rows
            .GroupBy(r => r.ProductId)
            .OrderBy(g => g.Key)
            .Select(g => new ProductMatch(g.Key, names[g.Key].Slug, names[g.Key].NameHe,
                g.Select(r => r.Sku).Order(StringComparer.Ordinal).ToList(), g.Min(r => r.EffectivePrice)))
            .ToList();
    }

    public async Task<IReadOnlyList<NearestProduct>> FindNearestAsync(float[] queryVector, string model, int limit, CancellationToken ct)
    {
        EmbeddingRules.Validate(queryVector);
        if (string.IsNullOrWhiteSpace(model))
            throw new RequestValidationException("invalid_model", "Embedding model name is required.");
        if (limit is < 1 or > MaxNearestLimit)
            throw new RequestValidationException("invalid_limit", $"Limit must be 1..{MaxNearestLimit}.");

        // Exact scan (no ANN index) over documents that are usable NOW: ready, same model,
        // current builder version, active product. <=> is pgvector's cosine distance.
        var vector = new Vector(queryVector);
        var builderVersion = SearchDocumentBuilder.Version;
        var rows = await db.Database.SqlQuery<NearestRow>($"""
            SELECT d.product_id AS "ProductId", (d.embedding <=> {vector})::double precision AS "Distance"
            FROM product_search_documents d
            JOIN products p ON p.id = d.product_id
            WHERE d.index_status = 'ready'
              AND d.embedding_model = {model.Trim()}
              AND d.builder_version = {builderVersion}
              AND p.is_active
            ORDER BY "Distance", d.product_id
            LIMIT {limit}
            """).ToListAsync(ct);
        return rows.Select(r => new NearestProduct(r.ProductId, r.Distance)).ToList();
    }

    private Task<List<long>> VisibleCategoryIdsAsync(CancellationToken ct) =>
        db.Database.SqlQuery<long>($"""
            WITH RECURSIVE visible AS (
                SELECT id FROM categories WHERE parent_id IS NULL AND is_active
                UNION ALL
                SELECT c.id FROM categories c JOIN visible v ON c.parent_id = v.id WHERE c.is_active
            ) CYCLE id SET visible_cycle USING visible_path
            SELECT id AS "Value" FROM visible WHERE NOT visible_cycle
            """).ToListAsync(ct);

    private sealed class NearestRow
    {
        public long ProductId { get; init; }
        public double Distance { get; init; }
    }
}
