using Microsoft.EntityFrameworkCore;
using Shopping.Application.Catalog;
using Shopping.Application.Catalog.Storefront;
using Shopping.Domain.Catalog;

namespace Shopping.Infrastructure.Persistence;

/// <summary>Untracked storefront reads. A page of products is loaded with split queries (no per-product query).</summary>
internal sealed class StorefrontQueries(ShoppingDbContext db) : IStorefrontQueries
{
    public async Task<CatalogSnapshot> LoadSnapshotAsync(CancellationToken ct) => new(
        await db.Categories.AsNoTracking().ToListAsync(ct),
        await db.AttributeDefinitions.AsNoTracking().ToListAsync(ct),
        await db.CategoryAttributes.AsNoTracking().ToListAsync(ct),
        await db.Colors.AsNoTracking().ToListAsync(ct),
        await db.Sizes.AsNoTracking().ToListAsync(ct));

    public async Task<IReadOnlyList<(long ProductId, long PrimaryCategoryId, long CategoryId)>> ListActiveMembershipsAsync(CancellationToken ct)
    {
        var primary = await db.Products.AsNoTracking().Where(p => p.IsActive)
            .Select(p => new { p.Id, p.PrimaryCategoryId }).ToListAsync(ct);
        var additional = await db.ProductCategories.AsNoTracking()
            .Join(db.Products.Where(p => p.IsActive), m => m.ProductId, p => p.Id, (m, p) => new { p.Id, p.PrimaryCategoryId, m.CategoryId })
            .ToListAsync(ct);
        return primary.Select(p => (p.Id, p.PrimaryCategoryId, p.PrimaryCategoryId))
            .Concat(additional.Select(a => (a.Id, a.PrimaryCategoryId, a.CategoryId)))
            .ToList();
    }

    public async Task<(IReadOnlyList<Product> Items, int Total)> ListProductsAsync(
        IReadOnlyCollection<long> visibleCategoryIds, IReadOnlyCollection<long>? inCategoryIds, int skip, int take, CancellationToken ct)
    {
        var visible = visibleCategoryIds.ToList();
        var products = db.Products.AsNoTracking()
            .Where(p => p.IsActive && visible.Contains(p.PrimaryCategoryId) && p.Variants.Any(v => v.IsActive));
        if (inCategoryIds is not null)
        {
            var within = inCategoryIds.ToList();
            products = products.Where(p => within.Contains(p.PrimaryCategoryId) || p.AdditionalCategories.Any(c => within.Contains(c.CategoryId)));
        }

        var total = await products.CountAsync(ct);
        var ids = await products.OrderBy(p => p.Id).Skip(skip).Take(take).Select(p => p.Id).ToListAsync(ct);
        if (ids.Count == 0) return ([], total);

        var page = await WithDetails().Where(p => ids.Contains(p.Id)).ToListAsync(ct);
        var order = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        return (page.OrderBy(p => order[p.Id]).ToList(), total);
    }

    public Task<Product?> FindProductAsync(string slug, CancellationToken ct) =>
        WithDetails().SingleOrDefaultAsync(p => p.Slug == slug, ct);

    private IQueryable<Product> WithDetails() => db.Products.AsNoTracking()
        .Include(p => p.Variants).ThenInclude(v => v.Color)
        .Include(p => p.Variants).ThenInclude(v => v.Size)
        .Include(p => p.Images)
        .Include(p => p.AdditionalCategories)
        .AsSplitQuery();
}
