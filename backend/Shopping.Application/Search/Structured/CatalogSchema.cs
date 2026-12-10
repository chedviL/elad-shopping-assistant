using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;

namespace Shopping.Application.Search.Structured;

public sealed record SchemaCategory(string Code, string? ParentCode, string NameHe, IReadOnlyList<string> SizeSystems, IReadOnlyList<string> AttributeKeys);

public sealed record SchemaColor(string Code, string NameHe, string Family);

public sealed record SchemaSizeSystem(string System, IReadOnlyList<string> Labels);

public sealed record SchemaAllowedValue(string Value, string LabelHe);

public sealed record SchemaAttribute(
    string Key, string LabelHe, string DataType, string? Unit, IReadOnlyList<SchemaAllowedValue> AllowedValues,
    IReadOnlyList<string> Synonyms, bool Filterable, IReadOnlyList<string> Operators);

public sealed record SchemaCapability(string Key, IReadOnlyList<string> Operators, IReadOnlyList<string> Inputs, string Meaning);

/// <summary>
/// CatalogSchemaSnapshot (spec §4): what a caller may ask for, generated from the live Registry. Only VISIBLE categories
/// are published (a hidden branch such as an archive is never offered to the model). <see cref="SchemaVersion"/> is a
/// hash of the content, so any Registry change gives a new version and a stale caller gets schema_mismatch.
/// </summary>
public sealed record CatalogSchemaSnapshot(
    string ContractVersion,
    string SchemaVersion,
    string SemanticRulesVersion,
    IReadOnlyList<SearchFields.CoreField> CoreFields,
    IReadOnlyList<string> PreferenceOperators,
    IReadOnlyList<string> SortOptions,
    IReadOnlyList<SchemaCategory> Categories,
    IReadOnlyList<SchemaColor> Colors,
    IReadOnlyList<SchemaSizeSystem> SizeSystems,
    IReadOnlyList<SchemaAttribute> Attributes,
    IReadOnlyList<SchemaCapability> Capabilities);

public static class CatalogSchema
{
    private static readonly JsonSerializerOptions HashOptions = new(JsonSerializerDefaults.Web);

    public static CatalogSchemaSnapshot Build(CatalogSnapshot catalog)
    {
        var tree = catalog.Tree;
        var bySlugOrder = catalog.Categories.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Slug, StringComparer.Ordinal).ToList();
        var categories = bySlugOrder
            .Where(c => tree.IsEffectivelyActive(c.Id))
            .Select(c => new SchemaCategory(
                c.Slug,
                c.ParentId is { } parent ? tree.Get(parent).Slug : null,
                c.NameHe,
                tree.AllowedSizeSystems(c.Id).ToList(),
                catalog.EffectiveAttributes(c.Id).Select(a => a.Definition.Key).ToList()))
            .ToList();

        var colors = catalog.Colors.OrderBy(c => c.Code, StringComparer.Ordinal)
            .Select(c => new SchemaColor(c.Code, c.NameHe, c.ColorFamily)).ToList();

        var sizes = catalog.Sizes.GroupBy(s => s.SizeSystem)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SchemaSizeSystem(g.Key, g.OrderBy(s => s.SortOrder).Select(s => s.Label).ToList()))
            .ToList();

        var attributes = catalog.Definitions.Where(d => d.IsActive).OrderBy(d => d.Key, StringComparer.Ordinal)
            .Select(d => new SchemaAttribute(
                d.Key, d.LabelHe, d.DataType.ToCode(), d.Unit,
                (d.AllowedValues ?? []).Select(v => new SchemaAllowedValue(v.Value, v.LabelHe)).ToList(),
                d.Synonyms.ToList(),
                d.IsFilterable,
                d.IsFilterable ? SearchFields.AttributeOperators(d.DataType) : []))
            .ToList();

        var capabilities = AvailableCapabilities(catalog)
            .Select(c => new SchemaCapability(c.Key, c.Operators, c.Inputs, c.Meaning)).ToList();

        var unversioned = new CatalogSchemaSnapshot(SearchFields.ContractVersion, "", SearchFields.SemanticRulesVersion,
            SearchFields.CoreFields, SearchFields.PreferenceOperators, SearchFields.SortOptions,
            categories, colors, sizes, attributes, capabilities);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(unversioned, HashOptions)));
        return unversioned with { SchemaVersion = "schema-" + Convert.ToHexStringLower(hash)[..16] };
    }

    /// <summary>A capability is offered only when every Registry key it reads exists, is active and has the expected type.</summary>
    public static IEnumerable<SearchFields.Capability> AvailableCapabilities(CatalogSnapshot catalog)
    {
        var defs = catalog.DefinitionsByKey;
        bool Has(string key, AttributeDataType type) => defs.TryGetValue(key, out var d) && d.IsActive && d.DataType == type;
        foreach (var capability in SearchFields.Capabilities)
        {
            var ok = capability.Key switch
            {
                SearchFields.SupportsLightRain => Has("waterproof", AttributeDataType.Boolean) && Has("water_resistant", AttributeDataType.Boolean),
                SearchFields.SupportsLaptopInches => Has("laptop_compartment", AttributeDataType.Boolean)
                    && (Has("max_laptop_inches", AttributeDataType.Decimal) || Has("max_laptop_inches", AttributeDataType.Integer)),
                SearchFields.SupportsSeason => Has("season", AttributeDataType.EnumList),
                _ => false,
            };
            if (ok) yield return capability;
        }
    }
}
