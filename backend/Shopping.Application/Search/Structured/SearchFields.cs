using Shopping.Domain.Attributes;

namespace Shopping.Application.Search.Structured;

/// <summary>
/// The search field vocabulary and operator matrix (spec §6.2, §7.2, §9.1). One place used by the normalizer and the
/// published schema snapshot, so what the model is told and what the server accepts cannot drift apart.
/// Dynamic attributes are NOT listed here: their keys, types and allowed values come from the live Registry.
/// </summary>
public static class SearchFields
{
    public const string ContractVersion = "1.0";

    /// <summary>Bumped whenever a semantic rule (capability, unit conversion, null policy) changes meaning.</summary>
    public const string SemanticRulesVersion = "rules-1";

    public const string AttributePrefix = "attribute.";
    public const string CapabilityPrefix = "capability.";

    public const string Category = "category";
    public const string Color = "color";
    public const string ColorFamily = "color_family";
    public const string Size = "size";
    public const string EffectivePrice = "effective_price";
    public const string OnSale = "on_sale";
    public const string Quantity = "quantity";
    public const string Sku = "sku";
    public const string ProductSlug = "product_slug";
    public const string Text = "text";

    /// <summary>Canonical key of the quantity requirement after normalization (stock of the same SKU).</summary>
    public const string StockQuantity = "stock_quantity";

    public const string SupportsLightRain = "supports_light_rain";
    public const string SupportsLaptopInches = "supports_laptop_inches";
    public const string SupportsSeason = "supports_season";

    public static readonly IReadOnlyList<string> SortOptions = ["relevance", "price_asc", "price_desc", "attribute_asc", "attribute_desc"];

    public sealed record CoreField(string Field, string Scope, IReadOnlyList<string> Operators, string ValueFormat);

    /// <summary>Hard-requirement operators per core field.</summary>
    public static readonly IReadOnlyList<CoreField> CoreFields =
    [
        new(Category, RequirementScopes.Product, ["eq", "in"], "category code; includes visible sub-categories and additional memberships"),
        new(Color, RequirementScopes.Sku, ["eq", "in", "neq"], "exact color code of the SKU"),
        new(ColorFamily, RequirementScopes.Sku, ["eq", "in", "neq"], "color family code (all shades of the family)"),
        new(Size, RequirementScopes.Sku, ["eq", "in", "neq"], "system:label, e.g. footwear_eu:38"),
        new(EffectivePrice, RequirementScopes.Sku, ["eq", "lt", "lte", "gt", "gte"], "ILS decimal string, at most 2 decimals; sale price when present"),
        new(OnSale, RequirementScopes.Sku, ["eq"], "true | false"),
        new(Quantity, RequirementScopes.Sku, ["eq"], "integer units required from the same SKU (1-100)"),
        new(Sku, RequirementScopes.Sku, ["eq", "in"], "exact SKU code"),
        new(ProductSlug, RequirementScopes.Product, ["eq", "in"], "exact product slug"),
        new(Text, RequirementScopes.Text, ["match_text"], "the requirement in the customer's words (not filtered in the structured route)"),
    ];

    /// <summary>Hard-requirement operators per Registry data type (spec §9.1). Text attributes are never hard filters.</summary>
    public static IReadOnlyList<string> AttributeOperators(AttributeDataType type) => type switch
    {
        AttributeDataType.Boolean => ["eq", "neq"],
        AttributeDataType.Integer or AttributeDataType.Decimal => ["eq", "neq", "lt", "lte", "gt", "gte"],
        AttributeDataType.Enum => ["eq", "neq", "in"],
        AttributeDataType.EnumList => ["contains", "not_contains", "contains_any", "contains_all"],
        _ => [],
    };

    public sealed record Capability(string Key, IReadOnlyList<string> Operators, IReadOnlyList<string> Inputs, string Meaning);

    /// <summary>
    /// Derived capabilities (spec §8.3, R/D06). Each declares the Registry keys it reads; if one is missing from the live
    /// Registry the capability is not offered and a request for it is rejected (fail closed).
    /// </summary>
    public static readonly IReadOnlyList<Capability> Capabilities =
    [
        new(SupportsLightRain, ["eq"], ["waterproof", "water_resistant"],
            "true when waterproof=true or water_resistant=true; both false = contradicted; otherwise unknown. Only 'true' is accepted."),
        new(SupportsLaptopInches, ["gte"], ["laptop_compartment", "max_laptop_inches"],
            "laptop compartment whose maximum screen size is at least the value (inches)."),
        new(SupportsSeason, ["eq"], ["season"],
            "season list contains the season or all_season."),
    ];

    /// <summary>Operators allowed in preferences (soft); lower/higher only for numeric fields, with no values.</summary>
    public static readonly IReadOnlyList<string> PreferenceOperators = ["eq", "in", "contains_any", "contains_all", "lte", "gte", "lower", "higher", "match_text"];

    /// <summary>Accepted unit spellings → (canonical unit, factor). Conversions are exact decimal multiplications.</summary>
    public static readonly IReadOnlyDictionary<string, (string Unit, decimal Factor)> UnitConversions =
        new Dictionary<string, (string, decimal)>(StringComparer.OrdinalIgnoreCase)
        {
            ["cm"] = ("cm", 1m), ["mm"] = ("cm", 0.1m), ["m"] = ("cm", 100m),
            ["g"] = ("g", 1m), ["kg"] = ("g", 1000m),
            ["l"] = ("l", 1m), ["ml"] = ("l", 0.001m),
            ["in"] = ("in", 1m), ["inch"] = ("in", 1m), ["inches"] = ("in", 1m),
        };

    public static readonly IReadOnlyList<string> CurrencyUnits = ["ILS", "₪", "NIS"];
}
