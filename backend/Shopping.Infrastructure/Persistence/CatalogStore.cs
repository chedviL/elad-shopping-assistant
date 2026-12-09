using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Search;

namespace Shopping.Infrastructure.Persistence;

/// <summary>EF Core implementation of the catalog write store. All SQL is parameterized.</summary>
internal sealed class CatalogStore(ShoppingDbContext db) : ICatalogStore
{
    /// <summary>Application-wide key of the catalog write lock (ASCII "ELADCATL").</summary>
    internal const long CatalogWriteLockKey = 0x454C41444341544C;

    public async Task InTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            await work(ct); // joins the caller's transaction (and its lock)
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Released automatically at commit/rollback. Serializes catalog writes across all API instances.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({CatalogWriteLockKey})", ct);
        await work(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task InRolledBackTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("A dry run cannot join an open transaction: its writes would be committed by the caller.");

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({CatalogWriteLockKey})", ct);
            await work(ct);
            await transaction.RollbackAsync(ct);
        }
        finally
        {
            db.ChangeTracker.Clear(); // entities from the rolled-back transaction must not be reused
        }
    }

    public async Task<CatalogSnapshot> LoadSnapshotAsync(CancellationToken ct) => new(
        await db.Categories.ToListAsync(ct),
        await db.AttributeDefinitions.ToListAsync(ct),
        await db.CategoryAttributes.ToListAsync(ct),
        await db.Colors.ToListAsync(ct),
        await db.Sizes.ToListAsync(ct));

    private IQueryable<Product> ProductsWithDetails => db.Products
        .Include(p => p.Variants).ThenInclude(v => v.Color)
        .Include(p => p.Variants).ThenInclude(v => v.Size)
        .Include(p => p.Images)
        .Include(p => p.AdditionalCategories)
        .AsSplitQuery(); // avoids a cartesian product of variants × images × categories

    public Task<Product?> FindProductBySlugAsync(string slug, CancellationToken ct) =>
        ProductsWithDetails.SingleOrDefaultAsync(p => p.Slug == slug, ct);

    public Task<Product?> FindProductBySkuAsync(string sku, CancellationToken ct) =>
        ProductsWithDetails.SingleOrDefaultAsync(p => p.Variants.Any(v => v.Sku == sku), ct);

    public async Task<IReadOnlyList<Product>> ListProductsByPrimaryCategoryAsync(IReadOnlyCollection<long> categoryIds, CancellationToken ct) =>
        await ProductsWithDetails.Where(p => categoryIds.Contains(p.PrimaryCategoryId)).OrderBy(p => p.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<Product>> ListProductsInCategoriesAsync(IReadOnlyCollection<long> categoryIds, CancellationToken ct) =>
        await ProductsWithDetails
            .Where(p => categoryIds.Contains(p.PrimaryCategoryId) || p.AdditionalCategories.Any(c => categoryIds.Contains(c.CategoryId)))
            .OrderBy(p => p.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Product>> ListProductsWithAttributeAsync(string attributeKey, CancellationToken ct)
    {
        // jsonb key-existence operator; the key is a bound parameter.
        var ids = await db.Database
            .SqlQuery<long>($"SELECT id AS \"Value\" FROM products WHERE attributes ? {attributeKey}")
            .ToListAsync(ct);
        return await ProductsWithDetails.Where(p => ids.Contains(p.Id)).OrderBy(p => p.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Product>> ListAllProductsAsync(CancellationToken ct) =>
        await ProductsWithDetails.OrderBy(p => p.Id).ToListAsync(ct);

    public Task<bool> ProductSlugExistsAsync(string slug, CancellationToken ct) =>
        db.Products.AnyAsync(p => p.Slug == slug, ct);

    public async Task<IReadOnlyCollection<string>> FindExistingSkusAsync(IReadOnlyCollection<string> skus, CancellationToken ct) =>
        await db.ProductVariants.Where(v => skus.Contains(v.Sku)).Select(v => v.Sku).ToListAsync(ct);

    public async Task<IReadOnlyCollection<string>> FindExistingStorageKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct) =>
        await db.ProductImages.Where(i => storageKeys.Contains(i.StorageKey)).Select(i => i.StorageKey).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<long, ProductSearchDocument>> FindSearchDocumentsAsync(IReadOnlyCollection<long> productIds, CancellationToken ct) =>
        await db.ProductSearchDocuments.Where(d => productIds.Contains(d.ProductId)).ToDictionaryAsync(d => d.ProductId, ct);

    public Task<ProductSearchDocument?> FindSearchDocumentAsync(long productId, CancellationToken ct) =>
        db.ProductSearchDocuments.SingleOrDefaultAsync(d => d.ProductId == productId, ct);

    public async Task<IReadOnlyList<ProductSearchDocument>> ListDocumentsNeedingEmbeddingAsync(
        string model, string builderVersion, int limit, CancellationToken ct) =>
        await db.ProductSearchDocuments.AsNoTracking()
            .Where(d => d.BuilderVersion == builderVersion
                && (d.IndexStatus != IndexStatus.Ready || d.EmbeddingModel != model)
                && db.Products.Any(p => p.Id == d.ProductId && p.IsActive))
            .OrderBy(d => d.ProductId)
            .Take(limit)
            .ToListAsync(ct);

    public void Add(Category category) => db.Categories.Add(category);
    public void Remove(Category category) => db.Categories.Remove(category);
    public void Add(Color color) => db.Colors.Add(color);
    public void Add(Size size) => db.Sizes.Add(size);
    public void Add(AttributeDefinition definition) => db.AttributeDefinitions.Add(definition);
    public void Add(CategoryAttribute link) => db.CategoryAttributes.Add(link);
    public void Remove(CategoryAttribute link) => db.CategoryAttributes.Remove(link);
    public void Add(Product product) => db.Products.Add(product);
    public void Add(ProductSearchDocument document) => db.ProductSearchDocuments.Add(document);

    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictException("concurrent_update", "The row was changed by another operation.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            throw new ConflictException("duplicate_key", $"A unique constraint was violated ({pg.ConstraintName}).", ex);
        }
    }
}
