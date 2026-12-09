using System.Text.Json;
using Shopping.Application.Catalog.Import;
using Shopping.CatalogTool.Validation;
using Shopping.Domain.Attributes;

namespace Shopping.Tests.Unit.CatalogTool;

/// <summary>
/// Validator rules on a tiny registry. Every test starts from a product with no errors and breaks ONE thing,
/// so a failing assertion names exactly the rule that stopped working.
/// </summary>
public sealed class CatalogValidatorTests
{
    private const string Slug = "acme-court-sneaker";
    private const string Description =
        "סניקרס יומיומית מעור חלק עם שרוכים שטוחים, סוליית גומי גמישה ותפר עדין לאורך הגפה. הבטנה הרכה והמדרס המרופד " +
        "נוחים להליכה ארוכה בעיר, והעיצוב הנקי משתלב עם מכנסיים ארוכים, ג'ינס או שמלה פשוטה.";

    private static readonly CatalogImportFile Registry = new(1,
        [new("white", "לבן", "white", "#FFFFFF"), new("black", "שחור", "black", "#000000")],
        [.. Enumerable.Range(36, 7).Select(n => new SizeImport("footwear_eu", n.ToString(), n * 10)), new("kids_eu", "116", 116)],
        [
            new("brand", "מותג", "Brand.", "enum", [new AllowedValue("acme", "אקמה")], null, [], true, true),
            new("target_audience", "מיועד ל", "Audience.", "enum_list",
                [new AllowedValue("women", "נשים"), new AllowedValue("men", "גברים"), new AllowedValue("girls", "בנות"), new AllowedValue("boys", "בנים")], null, [], true, true),
            new("material", "חומר", "Material.", "enum", [new AllowedValue("leather", "עור"), new AllowedValue("canvas", "קנבס")], null, [], true, true),
            new("waterproof", "עמיד למים", "Waterproof.", "boolean", null, null, [], true, true),
            new("water_resistant", "דוחה מים", "Water resistant.", "boolean", null, null, [], true, true),
            new("heel_height_cm", "גובה עקב", "Heel.", "decimal", null, "cm", [], true, true),
        ],
        [
            new("footwear", null, "הנעלה", null, 20, true, ["footwear_eu"],
            [
                new("brand", true, 1), new("target_audience", true, 2), new("material", true, 3),
                new("waterproof", false, 18), new("water_resistant", false, 19), new("heel_height_cm", false, 26),
            ]),
            new("sneakers", "footwear", "נעלי ספורט", null, 10, true, null, null),
            new("casual-sneakers", "sneakers", "סניקרס", null, 10, true, null, null),
            new("collections", null, "קולקציות", null, 90, true, [], null),
            new("travel", "collections", "טיולים", null, 30, true, null, null),
        ],
        []);

    private static readonly CatalogRules Rules = new(1, "2.1", "hash",
        new Dictionary<string, string> { ["casual-sneakers"] = "SNK" },
        ["travel"],
        new Dictionary<string, string> { ["white"] = "WHT", ["black"] = "BLK" },
        ["white", "black"],
        new Dictionary<string, BrandRule> { ["acme"] = new("אקמה", "mid", ["casual-sneakers"], ["W", "M", "U"], [1, 5]) },
        new Dictionary<string, int[]> { ["value"] = [0, 40], ["mid"] = [0, 100], ["premium"] = [60, 100] },
        new Dictionary<string, PriceRule> { ["casual-sneakers"] = new(["100", "500"], null) },
        new Dictionary<string, IReadOnlyDictionary<string, int>>
        {
            ["casual-sneakers"] = new Dictionary<string, int> { ["W"] = 1, ["M"] = 0, ["U"] = 0, ["G"] = 0, ["B"] = 0, ["K"] = 0 },
        },
        new CollectionTargets([0, 1], new Dictionary<string, int>(), 0),
        new Dictionary<string, string> { ["casual-sneakers"] = "footwear" });

    private static VariantImport Variant(string size, string color = "white", decimal price = 299.90m) =>
        new($"F-SNK-0001-{(color == "white" ? "WHT" : "BLK")}-{size}", color, "footwear_eu", size, price, null, 5, true);

    private static ProductImport Valid() => new(
        Slug, "casual-sneakers", null, "סניקרס מגרש מעור", Description,
        JsonDocument.Parse("""{"brand": "acme", "target_audience": ["women"], "material": "leather", "waterproof": false}""").RootElement.Clone(),
        true,
        [Variant("38"), Variant("39"), Variant("38", "black")],
        [new ImageImport($"catalog/products/{Slug}/00-three_quarter-white.webp", "white", "סניקרס מעור בלבן", 0, true)]);

    private static ProductImport WithAttributes(string json) => Valid() with { Attributes = JsonDocument.Parse(json).RootElement.Clone() };

    private static CatalogValidator.Outcome Validate(bool allowPendingImages = true, CatalogImportFile? registry = null, params ProductImport[] products)
    {
        var file = new CatalogImportFile(1, [], [], [], [], products.Length == 0 ? [Valid()] : products);
        return new CatalogValidator(Rules, registry ?? Registry, "catalog-registry.json")
            .Validate([("products.json", file)], new CatalogValidator.Options(CatalogValidator.Mode.Batch, allowPendingImages));
    }

    private static IEnumerable<string> Errors(CatalogValidator.Outcome o) => o.Issues.Where(i => i.Severity == Severity.Error).Select(i => i.RuleId);

    [Fact]
    public void The_baseline_product_has_no_errors() => Assert.Empty(Errors(Validate()));

    public static TheoryData<string, ProductImport> BrokenProducts => new()
    {
        { "S-06", Valid() with { Variants = [Variant("38", price: 299.905m), Variant("39")] } },
        { "V-04", Valid() with { Variants = [Variant("38"), Variant("39") with { Sku = "F-SNK-0001-WHT-40" }] } },
        { "B-18", Valid() with { Variants = [Variant("38") with { Sku = "M-SNK-0001-WHT-38" }] } },
        { "R-05", Valid() with { Variants = [Variant("38"), Variant("39") with { ColorCode = "teal", Sku = "F-SNK-0001-TEA-39" }] } },
        { "R-06", Valid() with { Variants = [Variant("38"), Variant("39") with { SizeLabel = "39.5", Sku = "F-SNK-0001-WHT-39.5" }] } },
        { "V-06", Valid() with { Variants = [Variant("38") with { SalePrice = 299.90m }] } },
        { "V-08", Valid() with { Variants = [Variant("38", price: 99.90m)] } },
        { "U-10", Valid() with { Variants = [Variant("38"), Variant("38") with { Sku = "F-SNK-0001-WHT-38X" }] } },
        { "V-03", Valid() with { Variants = [new VariantImport("F-SNK-0001-WHT-116", "white", "kids_eu", "116", 299.90m, null, 5, true)] } },
        { "B-03", WithAttributes("""{"brand": "acme", "target_audience": ["men"], "material": "leather"}""") }, // men's shoes start at 39; baseline has 38
        { "B-13", Valid() with { Variants = [Variant("38"), Variant("39") with { ColorCode = null, Sku = "F-SNK-0001-39" }] } },
        { "V-01", Valid() with { Variants = [Variant("38") with { IsActive = false }] } },
        { "A-02", WithAttributes("""{"brand": "acme", "target_audience": ["women"], "material": "עור"}""") },
        { "A-03", WithAttributes("""{"brand": "acme", "target_audience": [], "material": "leather"}""") },
        { "A-05", WithAttributes("""{"brand": "acme", "target_audience": ["women"]}""") },
        { "A-06", WithAttributes("""{"brand": "acme", "target_audience": ["women"], "material": "leather", "waterproof": null}""") },
        { "A-01", WithAttributes("""{"brand": "acme", "target_audience": ["women"], "material": "leather", "waterproof": "no"}""") },
        { "A-04", WithAttributes("""{"brand": "acme", "target_audience": ["women"], "material": "leather", "colour": "white"}""") },
        { "A-07", WithAttributes("""{"brand": "acme", "target_audience": ["women"], "material": "leather", "heel_height_cm": 2.3}""") },
        { "B-08", WithAttributes("""{"brand": "acme", "target_audience": ["women"], "material": "leather", "waterproof": true, "water_resistant": false}""") },
        { "B-17", Valid() with { Slug = "court-sneaker", Images = [new ImageImport("catalog/products/court-sneaker/00-three_quarter-white.webp", "white", "סניקרס מעור בלבן", 0, true)] } },
        { "B-11", Valid() with { NameHe = "סניקרס מעור – 20% הנחה" } },
        { "B-24", Valid() with { DescriptionHe = Description + " דגם כשר למהדרין." } },
        { "I-01", Valid() with { Images = [] } },
        { "I-03", Valid() with { Images = [new ImageImport($"catalog/products/{Slug}/00-front-white.webp", "white", "סניקרס מעור בלבן", 0, true)] } },
        { "V-13", Valid() with { Images = [new ImageImport($"catalog/products/{Slug}/00-three_quarter-black.webp", "black", "סניקרס מעור בשחור", 0, true)] } },
        { "R-03", Valid() with { PrimaryCategorySlug = "sneakers" } },
        { "R-04", Valid() with { AdditionalCategorySlugs = ["footwear-x"] } },
    };

    [Theory]
    [MemberData(nameof(BrokenProducts))]
    public void Each_rule_reports_its_own_error(string rule, ProductImport product) =>
        Assert.Contains(rule, Errors(Validate(products: product)));

    [Fact]
    public void Every_error_is_collected_not_only_the_first()
    {
        var product = WithAttributes("""{"brand": "acme", "target_audience": ["women"], "material": "עור"}""") with
        {
            NameHe = "סניקרס במבצע",
            Variants = [Variant("38", price: 299.905m), Variant("39") with { Sku = "F-SNK-0001-WHT-99" }],
            Images = [new ImageImport($"catalog/products/{Slug}/00-front-white.webp", "white", "סניקרס מעור בלבן", 0, true)],
        };

        var errors = Errors(Validate(products: product)).ToHashSet();

        Assert.Superset(new HashSet<string> { "A-02", "B-11", "S-06", "V-04", "I-03" }, errors);
    }

    [Fact]
    public void Pending_images_block_the_import_unless_explicitly_allowed()
    {
        Assert.Contains("I-07", Errors(Validate(allowPendingImages: false)));
        var allowed = Validate(allowPendingImages: true);
        Assert.DoesNotContain("I-07", Errors(allowed));
        Assert.Contains(allowed.Issues, i => i.RuleId == "I-07" && i.Severity == Severity.Warning);
    }

    [Fact]
    public void Batch_mode_checks_the_distribution_as_a_ceiling()
    {
        var second = Valid() with
        {
            Slug = "acme-court-sneaker-two",
            Variants = [Variant("38") with { Sku = "F-SNK-0002-WHT-38" }],
            Images = [new ImageImport("catalog/products/acme-court-sneaker-two/00-three_quarter-white.webp", "white", "סניקרס מעור בלבן", 0, true)],
        };
        Assert.DoesNotContain("C-01", Errors(Validate()));
        Assert.Contains("C-01", Errors(Validate(products: [Valid(), second])));
    }

    [Fact]
    public void Duplicates_across_products_are_reported()
    {
        var copy = Valid();
        var errors = Errors(Validate(products: [Valid(), copy])).ToList();
        Assert.Contains("U-06", errors);
        Assert.Contains("U-07", errors);
        Assert.Contains("U-08", errors);
        Assert.Contains("U-09", errors);
    }

    [Fact]
    public void Registry_rules_are_checked()
    {
        var broken = Registry with
        {
            Colors = [.. Registry.Colors!, new ColorImport("white", "לבן", "white", "#FFFFFF"), new ColorImport("teal", "טורקיז", "teal_family", "#008080")],
            AttributeDefinitions = [.. Registry.AttributeDefinitions!, new AttributeImport("weight_kg", "משקל", "Weight.", "decimal", null, "kg", [], true, true)],
            Categories = [new CategoryImport("orphan", "not-yet", "יתום", null, 1, true, null, null), .. Registry.Categories!],
        };
        var errors = Errors(Validate(registry: broken)).ToList();
        Assert.Contains("U-01", errors);
        Assert.Contains("B-01", errors);
        Assert.Contains("U-14", errors); // teal has no skuAbbr
        Assert.Contains("A-10", errors);
        Assert.Contains("R-01", errors);
    }

    [Fact]
    public void Unit_codes_of_the_validator_match_the_domain_list() =>
        Assert.Equal(["cm", "l", "g", "in"], AttributeUnits.All);
}
