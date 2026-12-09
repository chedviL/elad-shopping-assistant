using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;
using static Shopping.Tests.Unit.TestData;

namespace Shopping.Tests.Unit.Catalog;

public sealed class ProductTests
{
    private static readonly Color Black = NewColor(20, "black", "black");
    private static readonly Color White = NewColor(21, "white", "white");
    private static readonly Size Eu38 = NewSize(30, SizeSystems.FootwearEu, "38", 380);
    private static readonly Size Eu40 = NewSize(31, SizeSystems.FootwearEu, "40", 400);
    private static readonly Size Cloth38 = NewSize(32, SizeSystems.ClothingEu, "38", 380);

    private static Product NewProduct() => new("test-product", 4, "מוצר", "תיאור", ProductAttributes.Empty, Now);

    private static string Code(Action action) => Assert.Throws<DomainRuleException>(action).Code;

    [Fact]
    public void New_products_start_unpublished_and_cannot_be_published_without_an_active_variant()
    {
        var product = NewProduct();
        Assert.False(product.IsActive);
        Assert.Equal("product_without_active_variant", Code(() => product.Publish(Now)));

        product.AddVariant("SKU-1", Black, Eu38, 100m, null, 0, isActive: false, Now);
        Assert.Equal("product_without_active_variant", Code(() => product.Publish(Now)));

        product.SetVariantActive("SKU-1", true, Now);
        product.Publish(Now); // out of stock is fine: published ≠ available
        Assert.True(product.IsActive);
    }

    [Fact]
    public void The_last_active_variant_of_a_published_product_cannot_be_deactivated()
    {
        var product = NewProduct();
        product.AddVariant("SKU-1", Black, Eu38, 100m, null, 1, true, Now);
        product.Publish(Now);

        Assert.Equal("last_active_variant", Code(() => product.SetVariantActive("SKU-1", false, Now)));
        product.Unpublish(Now);
        product.SetVariantActive("SKU-1", false, Now);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-5, null)]
    [InlineData(10.001, null)]
    [InlineData(100, 0d)]
    [InlineData(100, 100.01)]
    public void Invalid_prices_are_rejected(double price, double? salePrice)
    {
        var code = Code(() => NewProduct().AddVariant("SKU-1", null, null, (decimal)price, (decimal?)salePrice, 1, true, Now));
        Assert.Contains(code, new[] { "invalid_price", "invalid_sale_price" });
    }

    [Fact]
    public void Sale_price_equal_to_price_is_allowed_and_is_the_effective_price()
    {
        var variant = NewProduct().AddVariant("SKU-1", null, null, 100m, 100m, 1, true, Now);
        Assert.Equal(100m, variant.EffectivePrice);
        variant.SetPricing(100m, 79.90m, Now);
        Assert.Equal(79.90m, variant.EffectivePrice);
        variant.SetPricing(100m, null, Now);
        Assert.Equal(100m, variant.EffectivePrice);
    }

    [Fact]
    public void Negative_stock_is_rejected() =>
        Assert.Equal("invalid_stock", Code(() => NewProduct().AddVariant("SKU-1", null, null, 10m, null, -1, true, Now)));

    [Fact]
    public void Duplicate_combination_is_rejected_including_missing_dimensions()
    {
        var sized = NewProduct();
        sized.AddVariant("SKU-1", Black, Eu38, 10m, null, 1, true, Now);
        Assert.Equal("duplicate_variant_combination", Code(() => sized.AddVariant("SKU-2", Black, Eu38, 10m, null, 1, true, Now)));

        var plain = NewProduct();
        plain.AddVariant("SKU-3", null, null, 10m, null, 1, true, Now);
        Assert.Equal("duplicate_variant_combination", Code(() => plain.AddVariant("SKU-4", null, null, 10m, null, 1, true, Now)));
    }

    [Fact]
    public void Variants_must_share_one_shape_and_one_size_system()
    {
        var product = NewProduct();
        product.AddVariant("SKU-1", Black, Eu38, 10m, null, 1, true, Now);
        Assert.Equal("inconsistent_variant_dimensions", Code(() => product.AddVariant("SKU-2", null, Eu40, 10m, null, 1, true, Now)));
        Assert.Equal("mixed_size_systems", Code(() => product.AddVariant("SKU-3", White, Cloth38, 10m, null, 1, true, Now)));
        product.AddVariant("SKU-4", White, Eu38, 10m, null, 1, true, Now);
    }

    [Fact]
    public void Sku_is_normalized_and_unique_within_the_product()
    {
        var product = NewProduct();
        var variant = product.AddVariant(" sku-1 ", Black, Eu38, 10m, null, 1, true, Now);
        Assert.Equal("SKU-1", variant.Sku);
        Assert.Equal("duplicate_sku", Code(() => product.AddVariant("SKU-1", White, Eu38, 10m, null, 1, true, Now)));
        Assert.Equal("invalid_sku", Code(() => product.AddVariant("bad sku!", White, Eu40, 10m, null, 1, true, Now)));
    }

    [Fact]
    public void Primary_category_cannot_be_an_additional_category()
    {
        var product = NewProduct();
        Assert.Equal("primary_category_duplicated", Code(() => product.AddAdditionalCategory(4, Now)));
        product.AddAdditionalCategory(5, Now);
        Assert.Equal("duplicate_category_membership", Code(() => product.AddAdditionalCategory(5, Now)));
        Assert.Equal("primary_category_duplicated", Code(() => product.ChangePrimaryCategory(5, Now)));
    }

    [Fact]
    public void Color_specific_images_must_use_a_variant_color_and_only_one_image_is_primary()
    {
        var product = NewProduct();
        product.AddVariant("SKU-1", Black, Eu38, 10m, null, 1, true, Now);

        Assert.Equal("image_color_not_in_variants", Code(() => product.AddImage("p/white.webp", White.Id, "לבן", 1, false)));
        product.AddImage("p/black.webp", Black.Id, "שחור", 1, false);
        product.AddImage("p/main.webp", null, "ראשית", 0, true);
        Assert.Equal("multiple_primary_images", Code(() => product.AddImage("p/other.webp", null, "עוד", 2, true)));
        Assert.Equal("duplicate_storage_key", Code(() => product.AddImage("p/main.webp", null, "שוב", 3, false)));
    }

    [Theory]
    [InlineData("https://bucket/x.webp")]
    [InlineData("/catalog/x.webp")]
    [InlineData("catalog/../x.webp")]
    [InlineData("catalog//x.webp")]
    public void Storage_keys_are_relative_object_paths_not_urls(string key) =>
        Assert.Equal("invalid_storage_key", Code(() => NewProduct().AddImage(key, null, "alt", 0, false)));
}
