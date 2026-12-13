using System.Globalization;
using Shopping.Application.Common;
using Shopping.Application.Conversations;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;

namespace Shopping.Application.Catalog.Storefront;

/// <summary>
/// Read-only storefront use cases: category navigation, paged product lists and the product page. No AI is involved.
/// Visibility follows the catalog rules: an active product whose primary category and its ancestors are active.
/// Image URLs are signed on every read (never stored), and an image is only ever shown for its own color.
/// </summary>
public sealed class StorefrontService(IStorefrontQueries queries, IImageUrlSigner signer)
{
    public const int DefaultPageSize = 24;
    public const int MaxPageSize = 48;
    private const string BrandKey = "brand";

    public async Task<CategoryTreeDto> GetCategoriesAsync(CancellationToken ct)
    {
        var snapshot = await queries.LoadSnapshotAsync(ct);
        var visible = VisibleIds(snapshot);
        var memberships = await queries.ListActiveMembershipsAsync(ct);

        // A product counts in a category when its primary category is visible and it belongs to that category's subtree.
        var productsByCategory = memberships.ToLookup(m => m.CategoryId, m => m.ProductId);
        var children = snapshot.Categories.Where(c => visible.Contains(c.Id) && c.ParentId is not null)
            .ToLookup(c => c.ParentId!.Value);
        var primaryVisible = memberships.Where(m => visible.Contains(m.PrimaryCategoryId)).Select(m => m.ProductId).ToHashSet();

        CategoryNodeDto Node(Category category, out HashSet<long> products)
        {
            products = productsByCategory[category.Id].Where(primaryVisible.Contains).ToHashSet();
            var nodes = new List<CategoryNodeDto>();
            foreach (var child in children[category.Id].OrderBy(c => c.DisplayOrder).ThenBy(c => c.Slug, StringComparer.Ordinal))
            {
                var node = Node(child, out var childProducts);
                products.UnionWith(childProducts);
                if (node.ProductCount > 0) nodes.Add(node);
            }
            return new CategoryNodeDto(category.Slug, category.NameHe, products.Count, nodes);
        }

        var roots = snapshot.Categories.Where(c => c.ParentId is null && visible.Contains(c.Id))
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.Slug, StringComparer.Ordinal)
            .Select(c => Node(c, out _))
            .Where(n => n.ProductCount > 0)
            .ToList();
        return new CategoryTreeDto(roots);
    }

    /// <summary>One page of products, optionally limited to a category and its subcategories (primary or additional).</summary>
    public async Task<ProductPageDto> ListProductsAsync(string? categorySlug, int? page, int? pageSize, CancellationToken ct)
    {
        var number = page ?? 1;
        var size = pageSize ?? DefaultPageSize;
        if (number < 1 || number > 10_000)
            throw new RequestValidationException("invalid_page", "page must be 1 or more.");
        if (size < 1 || size > MaxPageSize)
            throw new RequestValidationException("invalid_page_size", $"pageSize must be 1..{MaxPageSize}.");

        var snapshot = await queries.LoadSnapshotAsync(ct);
        var visible = VisibleIds(snapshot);
        CategoryRefDto? category = null;
        IReadOnlyCollection<long>? subtree = null;
        if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            var found = snapshot.Categories.FirstOrDefault(c => c.Slug == categorySlug.Trim());
            if (found is null || !visible.Contains(found.Id))
                throw new NotFoundException("category_not_found", "Category not found.");
            category = new CategoryRefDto(found.Slug, found.NameHe);
            subtree = snapshot.Tree.SelfAndDescendants(found.Id).Where(visible.Contains).ToList();
        }

        var (items, total) = await queries.ListProductsAsync(visible, subtree, (number - 1) * size, size, ct);
        var shown = items.Select(p => (Product: p, Card: ShownCard(p))).ToList();
        await signer.PrepareAsync(shown.Select(x => x.Card.Image?.StorageKey).OfType<string>().Distinct().ToList(), ct);
        var summaries = shown.Select(x => Summary(x.Product, x.Card, snapshot)).ToList();
        return new ProductPageDto(summaries, number, size, total, category);
    }

    /// <summary>Null = no such product, or not visible in the store (unpublished, or its category is hidden).</summary>
    public async Task<ProductDetailsDto?> GetProductAsync(string slug, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > 200) return null;
        var product = await queries.FindProductAsync(slug.Trim(), ct);
        if (product is null || !product.IsActive) return null;
        var snapshot = await queries.LoadSnapshotAsync(ct);
        if (!snapshot.Tree.IsEffectivelyActive(product.PrimaryCategoryId)) return null;

        var variants = ActiveVariants(product);
        if (variants.Count == 0) return null;
        var shown = Representative(product, variants);

        var sizes = variants.Where(v => v.Size is not null).Select(v => v.Size!).DistinctBy(s => s.Id)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Label, StringComparer.Ordinal)
            .Select(s => new SizeDto(s.Label, s.SortOrder)).ToList();
        var colors = Colors(variants);
        var colorOrder = colors.Select((c, i) => (c.Code, i)).ToDictionary(x => x.Code, x => x.i);
        var variantDtos = variants
            .OrderBy(v => v.Color is null ? -1 : colorOrder[v.Color.Code])
            .ThenBy(v => v.Size?.SortOrder ?? 0)
            .Select(v => new VariantDto(Id(v.Id), v.Sku, v.Color?.Code, v.Size?.Label, Money(v.EffectivePrice),
                v.SalePrice is null ? null : Money(v.Price), v.SalePrice is not null, v.IsAvailable))
            .ToList();

        var colorCodes = variants.Where(v => v.Color is not null).Select(v => v.Color!).DistinctBy(c => c.Id).ToDictionary(c => c.Id, c => c.Code);
        var gallery = ProductImageSelection.Ordered(product.Images)
            .Where(i => i.ColorId is null || colorCodes.ContainsKey(i.ColorId.Value)) // never an image of a color not on sale
            .ToList();
        await signer.PrepareAsync(gallery.Select(i => i.StorageKey).Distinct().ToList(), ct);
        var images = gallery
            .Select(i => new ProductImageEntryDto(i.ColorId is { } c ? colorCodes[c] : null, signer.Sign(i.StorageKey), i.AltText, i.IsPrimary))
            .ToList();

        var breadcrumb = snapshot.Tree.SelfAndAncestors(product.PrimaryCategoryId).Reverse()
            .Select(c => new CategoryRefDto(c.Slug, c.NameHe)).ToList();

        return new ProductDetailsDto(Id(product.Id), product.Slug, product.NameHe, Brand(product, snapshot), product.DescriptionHe,
            breadcrumb, colors, sizes, variants.Select(v => v.Size?.SizeSystem).FirstOrDefault(s => s is not null),
            variantDtos, images, Attributes(product, snapshot), Id(shown.Id));
    }

    /// <summary>The SKU a card shows and that SKU's image (chosen before signing, so the keys can be signed in one batch).</summary>
    private static (IReadOnlyList<ProductVariant> Variants, ProductVariant Shown, ProductImage? Image) ShownCard(Product product)
    {
        var variants = ActiveVariants(product);
        var shown = Representative(product, variants);
        return (variants, shown, ProductImageSelection.ForColor(product.Images, shown.ColorId).FirstOrDefault());
    }

    private ProductSummaryDto Summary(Product product, (IReadOnlyList<ProductVariant> Variants, ProductVariant Shown, ProductImage? Image) card,
        CatalogSnapshot snapshot)
    {
        var (variants, shown, image) = card;
        var available = variants.Where(v => v.IsAvailable).ToList();
        var priceFrom = available.Count > 0 && shown.IsAvailable
            && shown.EffectivePrice == available.Min(v => v.EffectivePrice)
            && available.Any(v => v.EffectivePrice != shown.EffectivePrice);
        var primary = snapshot.Tree.Get(product.PrimaryCategoryId);
        return new ProductSummaryDto(
            Id(product.Id), product.Slug, product.NameHe, Brand(product, snapshot), product.DescriptionHe,
            new CategoryRefDto(primary.Slug, primary.NameHe),
            new ShownVariantDto(Id(shown.Id), shown.Sku, shown.Color?.Code, shown.Color?.NameHe, Money(shown.EffectivePrice),
                shown.SalePrice is null ? null : Money(shown.Price), shown.SalePrice is not null,
                image is null ? null : new ProductImageDto(signer.Sign(image.StorageKey), image.AltText)),
            priceFrom, Colors(variants), available.Count > 0);
    }

    /// <summary>
    /// The SKU a card shows: the cheapest in-stock SKU whose color has its own image (so price, color and picture agree);
    /// else the cheapest in-stock SKU; else the cheapest active one. Ties: lowest id. Deterministic.
    /// </summary>
    private static ProductVariant Representative(Product product, IReadOnlyList<ProductVariant> variants)
    {
        var available = variants.Where(v => v.IsAvailable).ToList();
        var pool = available.Count > 0 ? available : variants.ToList();
        var pictured = pool.Where(v => ProductImageSelection.ForColor(product.Images, v.ColorId).Count > 0).ToList();
        return (pictured.Count > 0 ? pictured : pool).OrderBy(v => v.EffectivePrice).ThenBy(v => v.Id).First();
    }

    private static List<ProductVariant> ActiveVariants(Product product) =>
        product.Variants.Where(v => v.IsActive).OrderBy(v => v.Id).ToList();

    /// <summary>Colors in the order they first appear among the SKUs (the first one is the product's main color).</summary>
    private static List<ColorDto> Colors(IEnumerable<ProductVariant> variants) =>
        variants.Where(v => v.Color is not null).OrderBy(v => v.Id).Select(v => v.Color!).DistinctBy(c => c.Id)
            .Select(c => new ColorDto(c.Code, c.NameHe, c.HexCode)).ToList();

    private static string? Brand(Product product, CatalogSnapshot snapshot) =>
        product.Attributes.Get(BrandKey) is { Text: { } code } && snapshot.DefinitionsByKey.TryGetValue(BrandKey, out var definition)
            ? definition.LabelFor(code)
            : null;

    /// <summary>
    /// The product's facts in the registry's order for its category, with Hebrew labels. Unknown values are omitted, and
    /// yes/no facts are listed only when true (a list of "no" lines says little and reads like a claim).
    /// </summary>
    private static List<ProductAttributeDto> Attributes(Product product, CatalogSnapshot snapshot)
    {
        var result = new List<ProductAttributeDto>();
        foreach (var effective in snapshot.EffectiveAttributes(product.PrimaryCategoryId))
        {
            var definition = effective.Definition;
            if (!definition.IsActive || definition.Key == BrandKey) continue;
            var value = product.Attributes.Get(definition.Key);
            if (value is null) continue;
            if (definition.DataType == AttributeDataType.Boolean && !value.Boolean) continue;
            var text = Render(definition, value);
            if (!string.IsNullOrWhiteSpace(text)) result.Add(new ProductAttributeDto(definition.Key, definition.LabelHe, text));
        }
        return result;
    }

    private static string Render(AttributeDefinition definition, AttributeValue value) => definition.DataType switch
    {
        AttributeDataType.Boolean => value.Boolean ? "כן" : "לא",
        AttributeDataType.Integer or AttributeDataType.Decimal =>
            value.Number.ToString(CultureInfo.InvariantCulture) + (definition.Unit is null ? string.Empty : " " + AttributeUnits.LabelHe(definition.Unit)),
        AttributeDataType.Enum => definition.LabelFor(value.Text!),
        AttributeDataType.EnumList => string.Join(", ",
            (definition.AllowedValues ?? []).Where(a => value.TextList?.Contains(a.Value) == true).Select(a => a.LabelHe)),
        _ => value.Text ?? string.Empty,
    };

    private static HashSet<long> VisibleIds(CatalogSnapshot snapshot) =>
        snapshot.Categories.Where(c => snapshot.Tree.IsEffectivelyActive(c.Id)).Select(c => c.Id).ToHashSet();

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
