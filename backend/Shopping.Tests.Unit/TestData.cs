using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;

namespace Shopping.Tests.Unit;

/// <summary>Builds small in-memory catalogs. Ids are normally assigned by PostgreSQL, so tests set them explicitly.</summary>
internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    public static T WithId<T>(this T entity, long id) where T : class
    {
        typeof(T).GetProperty("Id")!.SetValue(entity, id);
        return entity;
    }

    public static Category NewCategory(long id, string slug, long? parentId = null, bool isActive = true, string[]? sizeSystems = null) =>
        new Category(slug, "קטגוריה " + slug, null, 0, parentId, sizeSystems, isActive).WithId(id);

    public static Color NewColor(long id, string code, string family) =>
        new Color(code, "צבע " + code, family, "#000000").WithId(id);

    public static Size NewSize(long id, string system, string label, int order) => new Size(system, label, order).WithId(id);

    public static AttributeDefinition NewAttribute(long id, string key, AttributeDataType type, params string[] allowed) =>
        new AttributeDefinition(key, "תווית " + key, "desc", type,
            type.IsEnumeration() ? allowed.Select(a => new AllowedValue(a, "ת-" + a)) : null,
            type.IsNumeric() && key.EndsWith("_liters", StringComparison.Ordinal) ? "l" : null,
            null, true, true).WithId(id);

    public static ProductAttributes Attrs(params (string Key, AttributeValue Value)[] values) =>
        ProductAttributes.From(values.Select(v => new KeyValuePair<string, AttributeValue>(v.Key, v.Value)));

    /// <summary>
    /// bags(1, no sizes) → backpacks(2); footwear(3, footwear_eu) → running(4); travel(5).
    /// material: enum required at bags; waterproof: boolean at bags; laptop_compartment: required at backpacks;
    /// material again at running (required) and footwear (optional, order 10).
    /// </summary>
    public static CatalogSnapshot Snapshot()
    {
        var categories = new[]
        {
            NewCategory(1, "bags", sizeSystems: []),
            NewCategory(2, "backpacks", 1),
            NewCategory(3, "footwear", sizeSystems: [SizeSystems.FootwearEu]),
            NewCategory(4, "running-shoes", 3),
            NewCategory(5, "travel"),
        };
        var definitions = new[]
        {
            NewAttribute(10, "material", AttributeDataType.Enum, "leather", "nylon", "mesh"),
            NewAttribute(11, "waterproof", AttributeDataType.Boolean),
            NewAttribute(12, "laptop_compartment", AttributeDataType.Boolean),
            NewAttribute(13, "compartments", AttributeDataType.Integer),
            NewAttribute(14, "capacity_liters", AttributeDataType.Decimal),
            NewAttribute(15, "intended_use", AttributeDataType.EnumList, "work", "travel", "running"),
            NewAttribute(16, "notes", AttributeDataType.Text),
        };
        var links = new[]
        {
            new CategoryAttribute(1, 10, isRequired: true, displayOrder: 10),
            new CategoryAttribute(1, 11, isRequired: false, displayOrder: 40),
            new CategoryAttribute(1, 13, isRequired: false, displayOrder: 30),
            new CategoryAttribute(1, 15, isRequired: false, displayOrder: 50),
            new CategoryAttribute(1, 16, isRequired: false, displayOrder: 60),
            new CategoryAttribute(2, 12, isRequired: true, displayOrder: 15),
            new CategoryAttribute(2, 14, isRequired: false, displayOrder: 35),
            new CategoryAttribute(3, 10, isRequired: false, displayOrder: 10),
            new CategoryAttribute(3, 11, isRequired: false, displayOrder: 30),
            new CategoryAttribute(4, 10, isRequired: true, displayOrder: 5),
        };
        var colors = new[] { NewColor(20, "black", "black"), NewColor(21, "white", "white"), NewColor(22, "navy", "blue") };
        var sizes = new[]
        {
            NewSize(30, SizeSystems.FootwearEu, "38", 380), NewSize(31, SizeSystems.FootwearEu, "40", 400),
            NewSize(32, SizeSystems.ClothingEu, "38", 380),
        };
        return new CatalogSnapshot(categories, definitions, links, colors, sizes);
    }
}
