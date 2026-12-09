using Shopping.Application.Catalog;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>
/// The critical invariant: color, size, effective price, stock and active status must all be satisfied
/// by the SAME SKU. Seeded city-running-shoe:
///   SHOE-CR-BLK-38  black / 38  349.00          stock 0
///   SHOE-CR-BLK-40  black / 40  349.00          stock 5
///   SHOE-CR-WHT-38  white / 38  299.00 → 199.00 stock 6
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class VariantMatchingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CatalogDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await postgres.CatalogDatabaseAsync(nameof(VariantMatchingTests));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<IReadOnlyList<ProductMatch>> Find(ProductQuery query) =>
        _db.RunAsync<ICatalogQueries, IReadOnlyList<ProductMatch>>(q => q.FindAvailableProductsAsync(query, Ct));

    private static ProductQuery Shoe(string? color = null, string? size = null, decimal? maxPrice = null, bool inStock = true) =>
        new(CategorySlug: "running-shoes", ColorCode: color, SizeSystem: size is null ? null : "footwear_eu",
            SizeLabel: size, MaxEffectivePrice: maxPrice, InStockOnly: inStock);

    [Fact]
    public async Task Black_38_in_stock_does_not_match_when_black_and_38_and_stock_come_from_different_skus()
    {
        Assert.Empty(await Find(Shoe("black", "38")));
    }

    [Fact]
    public async Task Each_real_sku_still_matches_on_its_own()
    {
        Assert.Equal(["SHOE-CR-BLK-40"], Assert.Single(await Find(Shoe("black", "40"))).MatchingSkus);
        Assert.Equal(["SHOE-CR-WHT-38"], Assert.Single(await Find(Shoe("white", "38"))).MatchingSkus);
        // Without the stock requirement the out-of-stock SKU is the (only) match.
        Assert.Equal(["SHOE-CR-BLK-38"], Assert.Single(await Find(Shoe("black", "38", inStock: false))).MatchingSkus);
    }

    [Fact]
    public async Task A_low_price_of_another_variant_cannot_satisfy_the_requested_skus_price()
    {
        // The only price ≤ 250 is the WHITE sale price, so "black up to 250" has no match.
        Assert.Empty(await Find(Shoe("black", maxPrice: 250m)));

        var cheap = Assert.Single(await Find(Shoe(maxPrice: 250m)));
        Assert.Equal(["SHOE-CR-WHT-38"], cheap.MatchingSkus);
        Assert.Equal(199.00m, cheap.MinEffectivePrice); // COALESCE(sale_price, price)
    }

    [Fact]
    public async Task Effective_price_uses_the_sale_price_of_the_same_sku()
    {
        // BAG-UWB-NVY: 249.90 → sale 199.90 but out of stock; BAG-UWB-BLK 249.90 in stock.
        var query = new ProductQuery(CategorySlug: "backpacks", MaxEffectivePrice: 200m);
        Assert.Empty(await Find(query));
        Assert.Equal(["BAG-UWB-NVY"], Assert.Single(await Find(query with { InStockOnly = false })).MatchingSkus);
    }

    [Fact]
    public async Task Exact_color_and_color_family_are_different_questions()
    {
        var navy = Assert.Single(await Find(new ProductQuery(CategorySlug: "outerwear", ColorCode: "navy")));
        Assert.Equal(["JKT-LR-NVY-M", "JKT-LR-NVY-S"], navy.MatchingSkus);

        var blue = Assert.Single(await Find(new ProductQuery(CategorySlug: "outerwear", ColorFamily: "blue")));
        Assert.Equal(["JKT-LR-LBL-M", "JKT-LR-NVY-M", "JKT-LR-NVY-S"], blue.MatchingSkus);
    }

    [Fact]
    public async Task Sizes_never_match_across_systems_and_missing_size_never_matches()
    {
        var footwear38 = await Find(new ProductQuery(SizeSystem: "footwear_eu", SizeLabel: "38"));
        Assert.Equal(["city-running-shoe"], footwear38.Select(m => m.Slug));

        var clothing38 = await Find(new ProductQuery(SizeSystem: "clothing_eu", SizeLabel: "38"));
        Assert.Equal(["classic-oxford-shirt"], clothing38.Select(m => m.Slug));

        // leather-handbag has no size: it is never returned for any size request.
        Assert.DoesNotContain(footwear38.Concat(clothing38), m => m.Slug == "leather-handbag");
    }
}
