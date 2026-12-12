using Shopping.Application.Conversations;
using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Domain.Catalog;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>Business rules of the catalog, through the real services and a real (seeded) PostgreSQL.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CatalogRulesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CatalogDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await postgres.CatalogDatabaseAsync(nameof(CatalogRulesTests));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task Products(Func<ProductService, Task> work) => _db.RunAsync(work);
    private Task Categories(Func<CategoryService, Task> work) => _db.RunAsync(work);
    private Task<IReadOnlyList<ProductMatch>> Find(ProductQuery query) =>
        _db.RunAsync<ICatalogQueries, IReadOnlyList<ProductMatch>>(q => q.FindAvailableProductsAsync(query, Ct));

    [Fact]
    public async Task Publication_without_variants_is_rejected_and_nothing_is_saved()
    {
        var slug = Unique("no-variants");
        await Rejects("product_without_active_variant", () => Products(s => s.CreateAsync(Shoe(slug, publish: true), Ct)));
        Assert.Equal(0L, await _db.ScalarAsync<long>("SELECT count(*) FROM products WHERE slug = $1", slug));

        await Products(s => s.CreateAsync(Shoe(slug, publish: false), Ct)); // a draft may exist without variants
        await Rejects("product_without_active_variant", () => Products(s => s.PublishAsync(slug, Ct)));
        Assert.False(await _db.ScalarAsync<bool>("SELECT is_active FROM products WHERE slug = $1", slug));
    }

    [Fact]
    public async Task Product_and_its_variants_are_created_atomically()
    {
        var slug = Unique("atomic");
        var sku = UniqueSku("ATOM");
        // Second variant reuses an existing SKU → the whole product must roll back.
        await Rejects("duplicate_sku", () => Products(s => s.CreateAsync(Shoe(slug, true,
            new VariantInput(sku, "black", "footwear_eu", "41", 100m, null, 1),
            new VariantInput("SHOE-CR-BLK-40", "white", "footwear_eu", "41", 100m, null, 1)), Ct)));
        Assert.Equal(0L, await _db.ScalarAsync<long>("SELECT count(*) FROM products WHERE slug = $1", slug));
        Assert.Equal(0L, await _db.ScalarAsync<long>("SELECT count(*) FROM product_variants WHERE sku = $1", sku));
    }

    [Fact]
    public async Task Duplicate_variant_combination_is_rejected()
    {
        await Rejects("duplicate_variant_combination", () => Products(s => s.AddVariantAsync("city-running-shoe",
            new VariantInput(UniqueSku("DUP"), "black", "footwear_eu", "40", 100m, null, 1), Ct)));
        await Rejects("duplicate_variant_combination", () => Products(s => s.AddVariantAsync("leather-handbag",
            new VariantInput(UniqueSku("DUP"), null, null, null, 100m, null, 1), Ct))); // NULL color + NULL size
    }

    [Fact]
    public async Task Invalid_price_sale_price_and_stock_are_rejected()
    {
        await Rejects("invalid_price", () => Products(s => s.UpdateVariantPricingAsync("BAG-LHB-001", 0m, null, Ct)));
        await Rejects("invalid_sale_price", () => Products(s => s.UpdateVariantPricingAsync("BAG-LHB-001", 100m, 150m, Ct)));
        await Rejects("invalid_stock", () => Products(s => s.SetVariantStockAsync("BAG-LHB-001", -1, Ct)));
        Assert.Equal(389.00m, await _db.ScalarAsync<decimal>("SELECT price FROM product_variants WHERE sku = 'BAG-LHB-001'"));
    }

    [Fact]
    public async Task References_to_missing_categories_colors_or_sizes_are_rejected()
    {
        await Rejects("category_not_found", () => Products(s => s.CreateAsync(Shoe(Unique("x"), false) with { PrimaryCategorySlug = "nope" }, Ct)));
        await Rejects("color_not_found", () => Products(s => s.CreateAsync(Shoe(Unique("x"), true,
            new VariantInput(UniqueSku("X"), "purple", "footwear_eu", "38", 10m, null, 1)), Ct)));
        await Rejects("size_not_found", () => Products(s => s.CreateAsync(Shoe(Unique("x"), true,
            new VariantInput(UniqueSku("X"), "black", "footwear_eu", "50", 10m, null, 1)), Ct)));
    }

    [Fact]
    public async Task Category_memberships_cannot_duplicate_or_repeat_the_primary_category()
    {
        await Rejects("duplicate_category_membership", () => Products(s => s.AddAdditionalCategoryAsync("urban-work-backpack", "travel", Ct)));
        await Rejects("primary_category_duplicated", () => Products(s => s.AddAdditionalCategoryAsync("urban-work-backpack", "backpacks", Ct)));
        await Rejects("primary_category_duplicated", () => Products(s => s.ChangePrimaryCategoryAsync("urban-work-backpack", "travel", Ct)));
    }

    [Fact]
    public async Task Category_cycles_are_rejected()
    {
        await Rejects("category_cycle", () => Categories(s => s.MoveAsync("bags", "bags", Ct)));
        await Rejects("category_cycle", () => Categories(s => s.MoveAsync("bags", "backpacks", Ct))); // indirect
        Assert.Null(await _db.ScalarAsync<object>("SELECT parent_id FROM categories WHERE slug = 'bags'") as long?);
    }

    [Fact]
    public async Task A_move_that_would_invalidate_products_is_rejected()
    {
        // running-shoes products use footwear sizes; under bags no sizes are allowed.
        await Rejects("change_would_invalidate_products", () => Categories(s => s.MoveAsync("running-shoes", "bags", Ct)));
        Assert.Equal("footwear", await _db.ScalarAsync<string>(
            "SELECT p.slug FROM categories c JOIN categories p ON p.id = c.parent_id WHERE c.slug = 'running-shoes'"));
    }

    [Fact]
    public async Task Categories_with_products_cannot_be_deleted()
    {
        await Rejects("category_has_products", () => Categories(s => s.DeleteAsync("handbags", Ct)));
        await Rejects("category_has_children", () => Categories(s => s.DeleteAsync("bags", Ct)));

        var empty = Unique("empty");
        await Categories(s => s.CreateAsync(new CreateCategoryCommand(empty, "travel", "ריקה", null, 0, true, null), Ct));
        await Categories(s => s.DeleteAsync(empty, Ct));
        Assert.Equal(0L, await _db.ScalarAsync<long>("SELECT count(*) FROM categories WHERE slug = $1", empty));
    }

    [Fact]
    public async Task Size_system_must_suit_the_primary_category()
    {
        // bags allow no sizes; shirts override clothing to EU sizes only.
        await Rejects("size_system_not_allowed", () => Products(s => s.CreateAsync(Backpack(Unique("sized-bag"),
            """{"material": "nylon", "laptop_compartment": true}""", true,
            new VariantInput(UniqueSku("SB"), "black", "footwear_eu", "38", 10m, null, 1)), Ct)));
        await Rejects("size_system_not_allowed", () => Products(s => s.CreateAsync(new CreateProductCommand(
            Unique("alpha-shirt"), "shirts", [], "חולצה", "תיאור", AttributeJson.Parse("""{"material": "cotton"}"""),
            [new VariantInput(UniqueSku("AS"), "white", "clothing_alpha", "M", 10m, null, 1)], [], true), Ct)));
        // Changing the primary category re-validates sizes against the new category.
        await Rejects("size_system_not_allowed", () => Products(s => s.ChangePrimaryCategoryAsync("city-running-shoe", "handbags", Ct)));
    }

    [Fact]
    public async Task The_last_active_variant_of_a_published_product_cannot_be_deactivated() =>
        await Rejects("last_active_variant", () => Products(s => s.SetVariantActiveAsync("BAG-LHB-001", false, Ct)));

    [Fact]
    public async Task Image_rules_are_enforced_and_ordering_is_deterministic()
    {
        await Rejects("image_color_not_in_variants", () => Products(s => s.AddImageAsync("leather-handbag",
            new ImageInput("catalog/products/leather-handbag/black.webp", "black", "תיק שחור", 1, false), Ct)));
        await Rejects("multiple_primary_images", () => Products(s => s.AddImageAsync("leather-handbag",
            new ImageInput("catalog/products/leather-handbag/second.webp", null, "עוד", 1, true), Ct)));

        var images = await _db.RunAsync<ICatalogStore, IReadOnlyList<ProductImage>>(async store =>
            (await store.FindProductBySlugAsync("urban-work-backpack", Ct))!.Images);
        Assert.Equal(["catalog/products/urban-work-backpack/main.webp", "catalog/products/urban-work-backpack/navy.webp"],
            ProductImageSelection.Ordered(images).Select(i => i.StorageKey));
        var navyId = await _db.ScalarAsync<long>("SELECT id FROM colors WHERE code = 'navy'");
        var blackId = await _db.ScalarAsync<long>("SELECT id FROM colors WHERE code = 'black'");
        Assert.EndsWith("navy.webp", Assert.Single(ProductImageSelection.ForColor(images, navyId)).StorageKey);
        Assert.EndsWith("main.webp", Assert.Single(ProductImageSelection.ForColor(images, blackId)).StorageKey); // general fallback

        // The card image lookup applies the same rule per SKU: navy SKU -> navy image, black SKU -> the general one.
        var navySku = await _db.ScalarAsync<long>("SELECT v.id FROM product_variants v JOIN products p ON p.id = v.product_id " +
            "WHERE p.slug = 'urban-work-backpack' AND v.color_id = (SELECT id FROM colors WHERE code = 'navy') ORDER BY v.id LIMIT 1");
        var blackSku = await _db.ScalarAsync<long>("SELECT v.id FROM product_variants v JOIN products p ON p.id = v.product_id " +
            "WHERE p.slug = 'urban-work-backpack' AND v.color_id = (SELECT id FROM colors WHERE code = 'black') ORDER BY v.id LIMIT 1");
        var chosen = await _db.RunAsync<IProductImageLookup, IReadOnlyDictionary<long, CardImage>>(
            lookup => lookup.ForVariantsAsync([navySku, blackSku], Ct));
        Assert.EndsWith("navy.webp", chosen[navySku].StorageKey);
        Assert.EndsWith("main.webp", chosen[blackSku].StorageKey);
    }

    [Fact]
    public async Task Parent_category_queries_include_descendants()
    {
        var bags = await Find(new ProductQuery(CategorySlug: "bags", InStockOnly: false));
        Assert.Equal(["leather-handbag", "urban-work-backpack"], bags.Select(m => m.Slug).Order());
        var footwear = await Find(new ProductQuery(CategorySlug: "footwear"));
        Assert.Equal(["city-running-shoe", "waterproof-hiking-boot"], footwear.Select(m => m.Slug).Order());
    }

    [Fact]
    public async Task A_product_in_several_categories_or_with_several_matching_skus_appears_once()
    {
        var travel = await Find(new ProductQuery(CategorySlug: "travel"));
        Assert.Equal(["light-rain-jacket", "urban-work-backpack"], travel.Select(m => m.Slug).Order());

        var all = await Find(new ProductQuery());
        Assert.Equal(all.Count, all.Select(m => m.ProductId).Distinct().Count());
        var jacket = Assert.Single(all, m => m.Slug == "light-rain-jacket");
        Assert.Equal(["JKT-LR-LBL-M", "JKT-LR-NVY-M", "JKT-LR-NVY-S"], jacket.MatchingSkus); // inactive LBL-L excluded
    }

    [Fact]
    public async Task Inactive_products_inactive_variants_and_out_of_stock_products_are_not_available()
    {
        var available = await Find(new ProductQuery());
        Assert.DoesNotContain(available, m => m.Slug == "canvas-tote-retired");     // inactive product, in stock
        Assert.DoesNotContain(available, m => m.Slug == "wool-winter-coat");        // every SKU out of stock
        Assert.DoesNotContain(available.SelectMany(m => m.MatchingSkus), s => s == "JKT-LR-LBL-L");

        var includingOutOfStock = await Find(new ProductQuery(InStockOnly: false));
        Assert.Contains(includingOutOfStock, m => m.Slug == "wool-winter-coat");
        Assert.DoesNotContain(includingOutOfStock, m => m.Slug == "canvas-tote-retired");
    }

    [Fact]
    public async Task Inactive_categories_and_their_descendants_are_hidden()
    {
        var visible = await _db.RunAsync<ICatalogQueries, IReadOnlyList<VisibleCategory>>(q => q.ListVisibleCategoriesAsync(Ct));
        Assert.DoesNotContain(visible, c => c.Slug == "summer-collection");
        Assert.DoesNotContain(visible, c => c.Slug == "summer-sale"); // active itself, but its parent is not
        Assert.Contains(visible, c => c.Slug == "travel");

        Assert.Empty(await Find(new ProductQuery(CategorySlug: "summer-sale")));
        // The shirt stays available through its (visible) primary category.
        Assert.Contains(await Find(new ProductQuery(CategorySlug: "shirts")), m => m.Slug == "classic-oxford-shirt");
    }

    [Fact]
    public async Task Unknown_codes_in_a_query_are_errors_not_empty_results()
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => Find(new ProductQuery(ColorCode: "turquoise")));
        Assert.Equal("unknown_color", ex.Code);
        ex = await Assert.ThrowsAsync<RequestValidationException>(() => Find(new ProductQuery(SizeSystem: "footwear_eu", SizeLabel: "99")));
        Assert.Equal("unknown_size", ex.Code);
    }
}
