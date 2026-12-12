using Shopping.Domain.Catalog;

namespace Shopping.Application.Catalog.Storefront;

/// <summary>
/// Read-only storefront data (no tracking). Products come with their variants (color, size), images and additional
/// categories loaded in a fixed number of queries per call, never one query per product.
/// </summary>
public interface IStorefrontQueries
{
    /// <summary>Categories, registry, links, colors and sizes, untracked.</summary>
    Task<CatalogSnapshot> LoadSnapshotAsync(CancellationToken ct);

    /// <summary>
    /// Every category membership of every active product: one row for its primary category and one per additional
    /// category, each with the product's primary category (a product is shown only when that one is visible).
    /// </summary>
    Task<IReadOnlyList<(long ProductId, long PrimaryCategoryId, long CategoryId)>> ListActiveMembershipsAsync(CancellationToken ct);

    /// <summary>
    /// Active products whose primary category is in <paramref name="visibleCategoryIds"/> and, when
    /// <paramref name="inCategoryIds"/> is given, whose primary or additional category is in it. Catalog order (id).
    /// </summary>
    Task<(IReadOnlyList<Product> Items, int Total)> ListProductsAsync(
        IReadOnlyCollection<long> visibleCategoryIds, IReadOnlyCollection<long>? inCategoryIds, int skip, int take, CancellationToken ct);

    /// <summary>The product by slug with its details, active or not (the caller decides visibility).</summary>
    Task<Product?> FindProductAsync(string slug, CancellationToken ct);
}
