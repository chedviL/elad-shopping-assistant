namespace Shopping.Application.Catalog;

/// <summary>
/// Minimal structured product query (NOT the search engine — that is Phase 3).
/// Every variant-level condition is evaluated on the SAME SKU.
/// </summary>
/// <param name="CategorySlug">Includes descendants and additional-category memberships.</param>
/// <param name="ColorCode">Exact color (e.g. navy).</param>
/// <param name="ColorFamily">Broader family (e.g. blue matches navy and light_blue).</param>
/// <param name="SizeSystem">Required together with <paramref name="SizeLabel"/>; sizes never match across systems.</param>
/// <param name="SizeLabel">A variant without a size never matches a size request.</param>
/// <param name="MaxEffectivePrice">Compared with COALESCE(sale_price, price) of the same SKU.</param>
/// <param name="InStockOnly">Only SKUs with stock &gt; 0.</param>
public sealed record ProductQuery(
    string? CategorySlug = null,
    string? ColorCode = null,
    string? ColorFamily = null,
    string? SizeSystem = null,
    string? SizeLabel = null,
    decimal? MaxEffectivePrice = null,
    bool InStockOnly = true);

/// <summary>One product (never duplicated) with the SKUs that satisfied every condition.</summary>
public sealed record ProductMatch(long ProductId, string Slug, string NameHe, IReadOnlyList<string> MatchingSkus, decimal MinEffectivePrice);

public sealed record VisibleCategory(long Id, long? ParentId, string Slug, string NameHe, int DisplayOrder);

public sealed record NearestProduct(long ProductId, double Distance);

/// <summary>Read-side catalog queries (no tracking, parameterized SQL/LINQ only).</summary>
public interface ICatalogQueries
{
    /// <summary>Categories that are active AND have only active ancestors, ordered for navigation.</summary>
    Task<IReadOnlyList<VisibleCategory>> ListVisibleCategoriesAsync(CancellationToken ct);

    /// <summary>The visible category and its visible descendants (recursive CTE). Empty if the category is not visible.</summary>
    Task<IReadOnlyList<long>> GetVisibleSubtreeIdsAsync(string categorySlug, CancellationToken ct);

    /// <summary>
    /// Products that can be recommended as available: product active, primary category visible,
    /// and at least one active SKU satisfying ALL conditions at once.
    /// </summary>
    Task<IReadOnlyList<ProductMatch>> FindAvailableProductsAsync(ProductQuery query, CancellationToken ct);

    /// <summary>
    /// Exact cosine ranking over documents that are usable right now: status ready, same embedding model,
    /// current builder version, active product. Stale, pending, failed or other-model vectors are never compared.
    /// </summary>
    Task<IReadOnlyList<NearestProduct>> FindNearestAsync(float[] queryVector, string model, int limit, CancellationToken ct);
}
