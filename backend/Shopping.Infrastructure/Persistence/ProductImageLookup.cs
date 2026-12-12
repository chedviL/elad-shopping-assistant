using Microsoft.EntityFrameworkCore;
using Shopping.Application.Conversations;
using Shopping.Domain.Catalog;

namespace Shopping.Infrastructure.Persistence;

internal sealed class ProductImageLookup(ShoppingDbContext db) : IProductImageLookup
{
    public async Task<IReadOnlyDictionary<long, CardImage>> ForVariantsAsync(IReadOnlyCollection<long> variantIds, CancellationToken ct)
    {
        if (variantIds.Count == 0) return new Dictionary<long, CardImage>();
        var variants = await db.ProductVariants.AsNoTracking()
            .Where(v => variantIds.Contains(v.Id))
            .Select(v => new { v.Id, v.ProductId, v.ColorId })
            .ToListAsync(ct);
        var productIds = variants.Select(v => v.ProductId).Distinct().ToList();
        var images = (await db.ProductImages.AsNoTracking().Where(i => productIds.Contains(i.ProductId)).ToListAsync(ct))
            .ToLookup(i => i.ProductId);
        var result = new Dictionary<long, CardImage>();
        foreach (var v in variants)
        {
            var chosen = ProductImageSelection.ForColor(images[v.ProductId], v.ColorId).FirstOrDefault();
            if (chosen is not null) result[v.Id] = new CardImage(chosen.StorageKey, chosen.AltText);
        }
        return result;
    }
}
