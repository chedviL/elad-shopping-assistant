using System.Text;
using Shopping.Application.Catalog.Import;
using Shopping.Domain.Common;

namespace Shopping.Tests.Unit.Catalog;

/// <summary>
/// The import reader is strict: every field must be present. A missing field must never become a silent
/// default (isActive=true, price=0, allowedSizeSystems=inherit). Unknown values are written as explicit null.
/// </summary>
public sealed class CatalogImportJsonTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private const string Variant =
        """{"sku": "BAG-001", "colorCode": null, "sizeSystem": null, "sizeLabel": null, "price": 249.90, "salePrice": null, "stockQuantity": 3, "isActive": false}""";

    private const string FileTemplate =
        """
        {"formatVersion": 1, "colors": [], "sizes": [], "attributeDefinitions": [], "categories": [], "products": [{
          "slug": "bag", "primaryCategorySlug": "bags", "additionalCategorySlugs": null, "nameHe": "תיק", "descriptionHe": "תיאור",
          "attributes": {}, "isActive": false, "variants": [VARIANT], "images": []}]}
        """;

    private static string File(string variant) => FileTemplate.Replace("VARIANT", variant, StringComparison.Ordinal);

    private static Task<CatalogImportFile> Read(string json) =>
        CatalogImportJson.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(json)), Ct);

    [Fact]
    public async Task A_complete_file_with_explicit_nulls_is_read_exactly()
    {
        var file = await Read(File(Variant));

        var variant = Assert.Single(Assert.Single(file.Products!).Variants!);
        Assert.False(variant.IsActive);
        Assert.Equal(249.90m, variant.Price);
        Assert.Null(variant.SalePrice);
        Assert.Null(file.Products![0].AdditionalCategorySlugs);
    }

    [Theory]
    [InlineData("isActive")]     // used to default silently to true
    [InlineData("price")]        // used to default silently to 0
    [InlineData("stockQuantity")]
    [InlineData("salePrice")]    // nullable, but still must be written (as null when unknown)
    [InlineData("sizeSystem")]
    public async Task A_missing_variant_field_is_rejected(string field)
    {
        var withoutField = string.Join(", ", Variant.Trim('{', '}').Split(", ").Where(p => !p.StartsWith($"\"{field}\":", StringComparison.Ordinal)));
        Assert.NotEqual(Variant.Trim('{', '}'), withoutField);

        var error = await Assert.ThrowsAsync<DomainRuleException>(() => Read(File("{" + withoutField + "}")));
        Assert.Equal("invalid_import_file", error.Code);
        Assert.Contains(field, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_category_field_is_rejected()
    {
        const string json =
            """
            {"formatVersion": 1, "colors": [], "sizes": [], "attributeDefinitions": [], "products": [], "categories": [
              {"slug": "bags", "parentSlug": null, "nameHe": "תיקים", "descriptionHe": null, "displayOrder": 0, "isActive": true, "attributes": null}]}
            """;

        var error = await Assert.ThrowsAsync<DomainRuleException>(() => Read(json));
        Assert.Equal("invalid_import_file", error.Code);
        Assert.Contains("allowedSizeSystems", error.Message, StringComparison.Ordinal);
    }
}
