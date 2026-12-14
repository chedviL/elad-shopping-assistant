using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Conversations;
using Shopping.Tests.Integration.Infrastructure;

namespace Shopping.Tests.Integration;

/// <summary>
/// The public storefront API over the seeded development catalog (real HTTP pipeline, real PostgreSQL):
/// visibility, counts, paging, one SKU per card (price + color + image), the product page and the public field names.
/// Seed facts used here (Seed/dev-catalog.json): city-running-shoe has black/38 349 (stock 0), black/40 349,
/// white/38 299→199 and a general + a white image; wool-winter-coat is sold out; canvas-tote-retired is unpublished;
/// summer-collection (and its summer-sale child) is inactive.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class StorefrontApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var connection = await postgres.CreateDatabaseAsync($"t_store_{Guid.NewGuid():N}"[..30]);
        _factory = new ApiFactory(connection,
            overrides: new Dictionary<string, string?> { ["Database:SeedDevelopmentCatalog"] = "true" },
            services: s => s.AddSingleton<IImageUrlSigner>(new PrefixSigner()));
        _client = (await _factory.SignedInAsync(Ct)).Http;
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<JsonElement> GetJson(string url, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await _client.GetAsync(url, Ct);
        Assert.Equal(expected, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
    }

    [Fact]
    public async Task The_category_tree_has_only_visible_categories_with_published_products_and_their_counts()
    {
        var roots = (await GetJson("/api/catalog/categories")).GetProperty("roots").EnumerateArray().ToList();
        Assert.Equal(["clothing", "footwear", "bags", "travel"], roots.Select(r => r.GetProperty("slug").GetString()));
        var count = roots.ToDictionary(r => r.GetProperty("slug").GetString()!, r => r.GetProperty("productCount").GetInt32());
        Assert.Equal(3, count["clothing"]);
        Assert.Equal(2, count["footwear"]);
        Assert.Equal(2, count["bags"]);   // the unpublished tote is not counted
        Assert.Equal(2, count["travel"]); // additional-category members
        var clothing = roots[0].GetProperty("children").EnumerateArray().Select(c => c.GetProperty("slug").GetString()).ToList();
        Assert.Equal(["outerwear", "shirts"], clothing);
    }

    [Fact]
    public async Task Products_are_paged_in_catalog_order_and_a_category_includes_its_subcategories_and_additional_members()
    {
        var all = await GetJson("/api/catalog/products?page=3&pageSize=3");
        Assert.Equal(7, all.GetProperty("totalCount").GetInt32());
        Assert.Single(all.GetProperty("items").EnumerateArray());

        var travel = await GetJson("/api/catalog/products?category=travel");
        Assert.Equal("טיולים", travel.GetProperty("category").GetProperty("nameHe").GetString()![..6]);
        Assert.Equal(["urban-work-backpack", "light-rain-jacket"],
            travel.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("slug").GetString()));

        var footwear = await GetJson("/api/catalog/products?category=footwear");
        Assert.Equal(2, footwear.GetProperty("totalCount").GetInt32());

        Assert.Equal("category_not_found", (await GetJson("/api/catalog/products?category=summer-sale", HttpStatusCode.NotFound)).GetProperty("code").GetString());
        Assert.Equal("category_not_found", (await GetJson("/api/catalog/products?category=nope", HttpStatusCode.NotFound)).GetProperty("code").GetString());
        Assert.Equal("invalid_page_size", (await GetJson("/api/catalog/products?pageSize=49", HttpStatusCode.BadRequest)).GetProperty("code").GetString());
        Assert.Equal("invalid_page", (await GetJson("/api/catalog/products?page=0", HttpStatusCode.BadRequest)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_card_shows_one_sku_its_price_its_color_and_that_colors_image()
    {
        var items = (await GetJson("/api/catalog/products?category=footwear")).GetProperty("items").EnumerateArray().ToList();
        var shoe = items.Single(i => i.GetProperty("slug").GetString() == "city-running-shoe");
        var shown = shoe.GetProperty("variant");
        Assert.Equal("SHOE-CR-WHT-38", shown.GetProperty("sku").GetString()); // the cheapest in-stock SKU
        Assert.Equal("white", shown.GetProperty("colorCode").GetString());
        Assert.Equal("199.00", shown.GetProperty("effectivePrice").GetString());
        Assert.Equal("299.00", shown.GetProperty("regularPrice").GetString());
        Assert.True(shown.GetProperty("onSale").GetBoolean());
        Assert.Contains("white", shown.GetProperty("image").GetProperty("url").GetString()); // the white image, signed
        Assert.True(shoe.GetProperty("priceFrom").GetBoolean()); // the other SKUs cost 349
        Assert.True(shoe.GetProperty("inStock").GetBoolean());
        Assert.Equal(["black", "white"], shoe.GetProperty("colors").EnumerateArray().Select(c => c.GetProperty("code").GetString()));

        var coat = (await GetJson("/api/catalog/products?category=outerwear")).GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("slug").GetString() == "wool-winter-coat");
        Assert.False(coat.GetProperty("inStock").GetBoolean());
        Assert.False(coat.GetProperty("priceFrom").GetBoolean());
    }

    [Fact]
    public async Task The_product_page_lists_every_active_sku_with_its_own_price_and_availability()
    {
        var shoe = await GetJson("/api/catalog/products/city-running-shoe");
        Assert.Equal(["footwear", "running-shoes"], shoe.GetProperty("breadcrumb").EnumerateArray().Select(c => c.GetProperty("slug").GetString()));
        Assert.Equal(["38", "40"], shoe.GetProperty("sizes").EnumerateArray().Select(s => s.GetProperty("label").GetString()));
        var variants = shoe.GetProperty("variants").EnumerateArray().ToDictionary(v => v.GetProperty("sku").GetString()!);
        Assert.Equal(3, variants.Count);
        Assert.False(variants["SHOE-CR-BLK-38"].GetProperty("inStock").GetBoolean());
        Assert.Equal("349.00", variants["SHOE-CR-BLK-40"].GetProperty("effectivePrice").GetString());
        Assert.Equal(JsonValueKind.Null, variants["SHOE-CR-BLK-40"].GetProperty("regularPrice").ValueKind);
        Assert.Equal(variants["SHOE-CR-WHT-38"].GetProperty("variantId").GetString(), shoe.GetProperty("defaultVariantId").GetString());
        var images = shoe.GetProperty("images").EnumerateArray().ToList();
        Assert.Equal(2, images.Count);
        Assert.Contains(images, i => i.GetProperty("colorCode").ValueKind == JsonValueKind.Null && i.GetProperty("isPrimary").GetBoolean());
        Assert.Contains(images, i => i.GetProperty("colorCode").GetString() == "white");
        Assert.All(images, i => Assert.StartsWith("https://signed.test/", i.GetProperty("url").GetString()));
        Assert.NotEmpty(shoe.GetProperty("attributes").EnumerateArray());

        Assert.Equal("product_not_found", (await GetJson("/api/catalog/products/canvas-tote-retired", HttpStatusCode.NotFound)).GetProperty("code").GetString());
        Assert.Equal("product_not_found", (await GetJson("/api/catalog/products/no-such-product", HttpStatusCode.NotFound)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_public_json_has_exactly_the_documented_fields()
    {
        var page = await GetJson("/api/catalog/products?category=running-shoes");
        Assert.Equal(["category", "items", "page", "pageSize", "totalCount"], Names(page));
        var card = page.GetProperty("items")[0];
        Assert.Equal(["brand", "category", "colors", "descriptionHe", "inStock", "nameHe", "priceFrom", "productId", "slug", "variant"], Names(card));
        Assert.Equal(["colorCode", "colorName", "effectivePrice", "image", "onSale", "regularPrice", "sku", "variantId"], Names(card.GetProperty("variant")));
        Assert.Equal(["code", "hex", "nameHe"], Names(card.GetProperty("colors")[0]));

        var product = await GetJson("/api/catalog/products/city-running-shoe");
        Assert.Equal(["attributes", "brand", "breadcrumb", "colors", "defaultVariantId", "descriptionHe", "images", "nameHe", "productId",
            "sizeSystem", "sizes", "slug", "variants"], Names(product));
        Assert.Equal(["colorCode", "effectivePrice", "inStock", "onSale", "regularPrice", "sizeLabel", "sku", "variantId"],
            Names(product.GetProperty("variants")[0]));
        Assert.Equal(["altText", "colorCode", "isPrimary", "url"], Names(product.GetProperty("images")[0]));

        var tree = await GetJson("/api/catalog/categories");
        Assert.Equal(["children", "nameHe", "productCount", "slug"], Names(tree.GetProperty("roots")[0]));
    }

    private static string[] Names(JsonElement e) => e.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Strict like the real signer: only a key prepared first gets a URL, so a call site that skips PrepareAsync shows up.</summary>
    private sealed class PrefixSigner : IImageUrlSigner
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _prepared = new();

        public Task PrepareAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct)
        {
            foreach (var key in storageKeys) _prepared[key] = true;
            return Task.CompletedTask;
        }

        public string? Sign(string storageKey) => _prepared.ContainsKey(storageKey) ? $"https://signed.test/{storageKey}" : null;
    }
}
