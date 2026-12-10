using System.Text.Json;
using Shopping.Application.Catalog;
using Shopping.Application.Search.Structured;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using static Shopping.Tests.Unit.TestData;

namespace Shopping.Tests.Unit.Search;

/// <summary>A small in-memory Registry with every attribute type, a hidden branch and the inputs of each capability.</summary>
internal static class StructuredSearchTestData
{
    public const string Schema = "schema-test";

    private static AttributeDefinition Def(long id, string key, AttributeDataType type, string? unit = null, bool filterable = true, params string[] allowed) =>
        new AttributeDefinition(key, "תווית " + key, "desc", type,
            type.IsEnumeration() ? allowed.Select(a => new AllowedValue(a, "ת-" + a)) : null, unit, null, filterable, true).WithId(id);

    /// <summary>
    /// bags(1) → backpacks(2); footwear(3, footwear_eu) → running-shoes(4); clothing(5, clothing_alpha + clothing_eu);
    /// collections(6) → archive(7, INACTIVE) → last-season(8, active but hidden by its parent).
    /// </summary>
    public static CatalogSnapshot Snapshot(bool withLightRainInputs = true)
    {
        var categories = new[]
        {
            NewCategory(1, "bags", sizeSystems: []),
            NewCategory(2, "backpacks", 1),
            NewCategory(3, "footwear", sizeSystems: [SizeSystems.FootwearEu]),
            NewCategory(4, "running-shoes", 3),
            NewCategory(5, "clothing", sizeSystems: [SizeSystems.ClothingAlpha, SizeSystems.ClothingEu]),
            NewCategory(6, "collections", sizeSystems: []),
            NewCategory(7, "archive", 6, isActive: false),
            NewCategory(8, "last-season", 7),
        };
        var definitions = new List<AttributeDefinition>
        {
            Def(10, "material", AttributeDataType.Enum, allowed: ["leather", "faux_leather", "nylon", "mesh"]),
            Def(11, "waterproof", AttributeDataType.Boolean),
            Def(13, "laptop_compartment", AttributeDataType.Boolean),
            Def(14, "max_laptop_inches", AttributeDataType.Decimal, "in"),
            Def(15, "weight_g", AttributeDataType.Integer, "g"),
            Def(16, "capacity_liters", AttributeDataType.Decimal, "l"),
            Def(17, "season", AttributeDataType.EnumList, allowed: ["spring", "summer", "autumn", "winter", "all_season"]),
            Def(18, "intended_use", AttributeDataType.EnumList, allowed: ["work", "travel", "running"]),
            Def(19, "care_instructions", AttributeDataType.Text, filterable: false),
            Def(20, "hood", AttributeDataType.Boolean),
        };
        if (withLightRainInputs) definitions.Add(Def(12, "water_resistant", AttributeDataType.Boolean));
        var links = definitions.Select((d, i) => new CategoryAttribute(1, d.Id, false, i)).ToList();
        var colors = new[]
        {
            NewColor(30, "black", "black"), NewColor(31, "white", "white"), NewColor(32, "off_white", "white"),
            NewColor(33, "navy", "blue"), NewColor(34, "blue", "blue"), NewColor(35, "red", "red"),
        };
        var sizes = new[]
        {
            NewSize(40, SizeSystems.FootwearEu, "38", 380), NewSize(41, SizeSystems.FootwearEu, "40", 400),
            NewSize(42, SizeSystems.ClothingEu, "38", 380), NewSize(43, SizeSystems.ClothingAlpha, "M", 30),
        };
        return new CatalogSnapshot(categories, definitions, links, colors, sizes);
    }

    public static IntentNormalizer Normalizer(CatalogSnapshot? catalog = null) => new(catalog ?? Snapshot(), Schema);

    public static WireClause C(string field, string op, params string[] values) => new(field, op, values, "מקור");

    public static WireClause CU(string field, string op, string value, string unit) => new(field, op, [value], "מקור", unit);

    public static SearchArguments Args(params WireClause[] must) => new([new WireBranch(must)]);

    public static NormalizedIntent Normalize(params WireClause[] must) => Normalizer().Normalize(Args(must), "m1", null);

    public static ProductFacts Product(string attributesJson, long primary = 2, params long[] additional) =>
        new(1, "p", primary, additional, JsonDocument.Parse(attributesJson).RootElement.Clone());

    public static VariantFacts Variant(string? color = "black", string? family = "black", string? sizeSystem = null, string? sizeLabel = null,
        decimal price = 100m, decimal? sale = null, int stock = 5, bool active = true) =>
        new(1, "SKU-1", color, family, sizeSystem, sizeLabel, price, sale, stock, active);
}
