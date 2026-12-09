using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Search;

namespace Shopping.Application.Catalog;

/// <summary>
/// Focused data access for catalog WRITE use cases (implemented with EF Core in Infrastructure).
/// Entities returned here are tracked: changes are persisted by <see cref="SaveChangesAsync"/>.
/// Not a generic repository: it exposes exactly the lookups the catalog rules need.
/// </summary>
public interface ICatalogStore
{
    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction that also holds the catalog write lock
    /// (a PostgreSQL transaction-level advisory lock). Catalog writes are therefore serialized, which
    /// makes read-check-write rules (hierarchy cycles, registry changes, publication) race-free.
    /// Joins the current transaction when one is already open (e.g. during an import).
    /// </summary>
    Task InTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct);

    /// <summary>
    /// Dry run: runs <paramref name="work"/> in one transaction under the SAME catalog write lock, then
    /// always rolls it back and forgets every tracked change. Writes made by <paramref name="work"/>
    /// (which join this transaction) are validated by the real database and never committed.
    /// </summary>
    Task InRolledBackTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct);

    /// <summary>Categories, registry, category links, colors and sizes (small by design; tracked).</summary>
    Task<CatalogSnapshot> LoadSnapshotAsync(CancellationToken ct);

    /// <summary>Product with variants (+color, size), images and additional categories.</summary>
    Task<Product?> FindProductBySlugAsync(string slug, CancellationToken ct);

    Task<Product?> FindProductBySkuAsync(string sku, CancellationToken ct);

    Task<IReadOnlyList<Product>> ListProductsByPrimaryCategoryAsync(IReadOnlyCollection<long> categoryIds, CancellationToken ct);

    /// <summary>Products whose primary OR additional category is in <paramref name="categoryIds"/>.</summary>
    Task<IReadOnlyList<Product>> ListProductsInCategoriesAsync(IReadOnlyCollection<long> categoryIds, CancellationToken ct);

    /// <summary>Products that store a value for <paramref name="attributeKey"/>.</summary>
    Task<IReadOnlyList<Product>> ListProductsWithAttributeAsync(string attributeKey, CancellationToken ct);

    Task<IReadOnlyList<Product>> ListAllProductsAsync(CancellationToken ct);

    Task<bool> ProductSlugExistsAsync(string slug, CancellationToken ct);

    Task<IReadOnlyCollection<string>> FindExistingSkusAsync(IReadOnlyCollection<string> skus, CancellationToken ct);

    Task<IReadOnlyCollection<string>> FindExistingStorageKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct);

    Task<IReadOnlyDictionary<long, ProductSearchDocument>> FindSearchDocumentsAsync(IReadOnlyCollection<long> productIds, CancellationToken ct);

    Task<ProductSearchDocument?> FindSearchDocumentAsync(long productId, CancellationToken ct);

    /// <summary>
    /// Documents of ACTIVE products, built with <paramref name="builderVersion"/>, that have no usable
    /// embedding for <paramref name="model"/> (pending, failed, or ready with another model). Not tracked.
    /// </summary>
    Task<IReadOnlyList<ProductSearchDocument>> ListDocumentsNeedingEmbeddingAsync(string model, string builderVersion, int limit, CancellationToken ct);

    void Add(Category category);
    void Remove(Category category);
    void Add(Color color);
    void Add(Size size);
    void Add(AttributeDefinition definition);
    void Add(CategoryAttribute link);
    void Remove(CategoryAttribute link);
    void Add(Product product);
    void Add(ProductSearchDocument document);

    /// <summary>
    /// Persists tracked changes atomically. Unique-constraint and optimistic-concurrency failures are
    /// translated to <see cref="Common.ConflictException"/> (codes <c>duplicate_key</c>, <c>concurrent_update</c>).
    /// </summary>
    Task SaveChangesAsync(CancellationToken ct);
}
