using System.Text.Json;
using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;

namespace Shopping.Application.Search.Structured;

/// <summary>
/// A normalized intent plus what was resolved from the catalog for it (visible category closures, attribute
/// definitions). Shared by the SQL compiler and the in-memory evaluator so both decide on the same inputs.
/// </summary>
public sealed class SearchPlan
{
    private SearchPlan(NormalizedIntent intent, IReadOnlyDictionary<string, long[]> categoryIds, long[] visibleCategoryIds,
        IReadOnlyDictionary<string, AttributeDefinition> definitions)
    {
        Intent = intent;
        CategoryIds = categoryIds;
        VisibleCategoryIds = visibleCategoryIds;
        Definitions = definitions;
    }

    public NormalizedIntent Intent { get; }

    /// <summary>Per category requirement id: the requested categories and their descendants, VISIBLE ones only (D07).</summary>
    public IReadOnlyDictionary<string, long[]> CategoryIds { get; }

    /// <summary>Categories that are active with every ancestor active; a public product's primary category is one of them.</summary>
    public long[] VisibleCategoryIds { get; }

    public IReadOnlyDictionary<string, AttributeDefinition> Definitions { get; }

    public IEnumerable<Requirement> AllRequirements => Intent.Branches.SelectMany(b => b.Requirements).Concat(Intent.Preferences);

    public static SearchPlan Create(NormalizedIntent intent, CatalogSnapshot catalog) => Create(intent, catalog, []);

    public static SearchPlan Create(NormalizedIntent intent, CatalogSnapshot catalog, IEnumerable<Requirement> extra)
    {
        var tree = catalog.Tree;
        var visible = catalog.Categories.Where(c => tree.IsEffectivelyActive(c.Id)).Select(c => c.Id).Order().ToArray();
        var visibleSet = visible.ToHashSet();
        var bySlug = catalog.Categories.ToDictionary(c => c.Slug, StringComparer.Ordinal);
        var categoryIds = new Dictionary<string, long[]>(StringComparer.Ordinal);
        foreach (var r in intent.Branches.SelectMany(b => b.Requirements).Concat(intent.Preferences).Concat(extra))
        {
            if (r.Key != SearchFields.Category) continue;
            categoryIds[r.RequirementId] = r.Value.AsCodes()
                .SelectMany(code => tree.SelfAndDescendants(bySlug[code].Id))
                .Where(visibleSet.Contains)
                .Distinct().Order().ToArray();
        }
        return new SearchPlan(intent, categoryIds, visible, catalog.DefinitionsByKey);
    }
}

/// <summary>Product-level facts as stored (attributes JSON object, primary + additional categories).</summary>
public sealed record ProductFacts(long ProductId, string Slug, long PrimaryCategoryId, IReadOnlyCollection<long> AdditionalCategoryIds, JsonElement Attributes);

/// <summary>One SKU row. Effective price = sale price when present, else price (no dates in the current contract).</summary>
public sealed record VariantFacts(
    long VariantId, string Sku, string? ColorCode, string? ColorFamily, string? SizeSystem, string? SizeLabel,
    decimal Price, decimal? SalePrice, int StockQuantity, bool IsActive)
{
    public decimal EffectivePrice => SalePrice ?? Price;
    public bool OnSale => SalePrice is { } sale && sale < Price;
}

public readonly record struct Evaluation(string Status, string Reason)
{
    public static readonly Evaluation Match = new(TruthStatuses.Verified, "value_match");
    public static readonly Evaluation Mismatch = new(TruthStatuses.Contradicted, "value_mismatch");
    public static readonly Evaluation Missing = new(TruthStatuses.Unknown, "missing_value");
    public static readonly Evaluation Invalid = new(TruthStatuses.Unknown, "invalid_data");
    public static readonly Evaluation Conflict = new(TruthStatuses.Unknown, "data_quality_conflict");
    public static readonly Evaluation TextPending = new(TruthStatuses.Pending, "insufficient_evidence");

    public static Evaluation Of(bool match) => match ? Match : Mismatch;
}

/// <summary>
/// The in-memory eligibility evaluator (spec §9.2–9.3): three-valued (Verified / Contradicted / Unknown) per requirement on
/// ONE product + ONE SKU. Missing is never false; a negation on a missing value is Unknown. The SQL compiler implements the
/// same table with SQL NULL as Unknown; integration tests assert both agree on every row of the real catalog.
/// </summary>
public static class EligibilityEvaluator
{
    public static Evaluation Evaluate(Requirement r, SearchPlan plan, ProductFacts product, VariantFacts variant)
    {
        switch (r.Key)
        {
            case SearchFields.Category:
                var ids = plan.CategoryIds[r.RequirementId];
                return Evaluation.Of(ids.Contains(product.PrimaryCategoryId) || product.AdditionalCategoryIds.Any(ids.Contains));
            case SearchFields.ProductSlug:
                return Evaluation.Of(r.Value.AsCodes().Contains(product.Slug));
            case SearchFields.Sku:
                return Evaluation.Of(r.Value.AsCodes().Contains(variant.Sku));
            case SearchFields.Color:
                return variant.ColorCode is null ? Evaluation.Missing : Codes(r, variant.ColorCode);
            case SearchFields.ColorFamily:
                return variant.ColorFamily is null ? Evaluation.Missing : Codes(r, variant.ColorFamily);
            case SearchFields.Size:
                // A product without sizes does not carry the requested size: a definite mismatch, not an unknown.
                // For neq it is unknown (spec §7.2: negation only where a size code exists).
                if (variant.SizeSystem is null || variant.SizeLabel is null)
                    return r.Operator == "neq" ? Evaluation.Missing : Evaluation.Mismatch;
                var hasSize = r.Value.AsSizes().Contains(new SizeKey(variant.SizeSystem, variant.SizeLabel));
                return Evaluation.Of(r.Operator == "neq" ? !hasSize : hasSize);
            case SearchFields.EffectivePrice:
                return Evaluation.Of(Compare(variant.EffectivePrice, r.Operator, r.Value.AsDecimal()));
            case SearchFields.OnSale:
                return Evaluation.Of(variant.OnSale == r.Value.AsBoolean());
            case SearchFields.StockQuantity:
                return Evaluation.Of(variant.StockQuantity >= r.Value.AsDecimal());
            case SearchFields.Text:
                return Evaluation.TextPending;
        }

        if (r.Scope == RequirementScopes.Derived) return EvaluateCapability(r, product.Attributes);
        return EvaluateAttribute(r, plan.Definitions[r.Key], product.Attributes);
    }

    /// <summary>Kleene AND over structured requirements (text is assessed later, never by structured logic).</summary>
    public static string Combine(IEnumerable<Evaluation> evaluations)
    {
        var result = TruthStatuses.Verified;
        foreach (var e in evaluations)
        {
            if (e.Status == TruthStatuses.Contradicted) return TruthStatuses.Contradicted;
            if (e.Status == TruthStatuses.Unknown) result = TruthStatuses.Unknown;
        }
        return result;
    }

    public static string EvaluateBranch(IntentBranch branch, SearchPlan plan, ProductFacts product, VariantFacts variant) =>
        Combine(branch.Requirements.Select(r => Evaluate(r, plan, product, variant)));

    private static Evaluation Codes(Requirement r, string actual) => r.Operator switch
    {
        "eq" => Evaluation.Of(actual == (string)r.Value.Value!),
        "neq" => Evaluation.Of(actual != (string)r.Value.Value!),
        "in" => Evaluation.Of(r.Value.AsCodes().Contains(actual)),
        _ => throw new InvalidOperationException($"Operator {r.Operator} on {r.Key}."),
    };

    public static bool Compare(decimal actual, string op, decimal expected) => op switch
    {
        "eq" => actual == expected,
        "neq" => actual != expected,
        "lt" => actual < expected,
        "lte" => actual <= expected,
        "gt" => actual > expected,
        "gte" => actual >= expected,
        _ => throw new InvalidOperationException($"Operator {op} is not a comparison."),
    };

    private static Evaluation EvaluateAttribute(Requirement r, AttributeDefinition definition, JsonElement attributes)
    {
        if (attributes.ValueKind != JsonValueKind.Object || !attributes.TryGetProperty(r.Key, out var value)) return Evaluation.Missing;
        switch (definition.DataType)
        {
            case AttributeDataType.Boolean:
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Evaluation.Invalid;
                var b = value.GetBoolean();
                return Evaluation.Of(r.Operator == "eq" ? b == r.Value.AsBoolean() : b != r.Value.AsBoolean());
            case AttributeDataType.Integer or AttributeDataType.Decimal:
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number)) return Evaluation.Invalid;
                return Evaluation.Of(Compare(number, r.Operator, r.Value.AsDecimal()));
            case AttributeDataType.Enum:
                return value.ValueKind != JsonValueKind.String ? Evaluation.Invalid : Codes(r, value.GetString()!);
            case AttributeDataType.EnumList:
                if (value.ValueKind != JsonValueKind.Array) return Evaluation.Invalid;
                var list = value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
                var codes = r.Value.AsCodes();
                return r.Operator switch
                {
                    "contains" => Evaluation.Of(list.Contains(codes[0])),
                    "not_contains" => Evaluation.Of(!list.Contains(codes[0])),
                    "contains_any" => Evaluation.Of(codes.Any(list.Contains)),
                    "contains_all" => Evaluation.Of(codes.All(list.Contains)),
                    _ => throw new InvalidOperationException($"Operator {r.Operator} on {r.Key}."),
                };
            default:
                return Evaluation.Invalid;
        }
    }

    private static bool? Bool(JsonElement attributes, string key) =>
        attributes.ValueKind == JsonValueKind.Object && attributes.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? v.GetBoolean() : null;

    private static decimal? Number(JsonElement attributes, string key) =>
        attributes.ValueKind == JsonValueKind.Object && attributes.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d)
            ? d : null;

    /// <summary>Derived capabilities (spec §8.3). Each mirrors one CASE expression in the SQL compiler.</summary>
    private static Evaluation EvaluateCapability(Requirement r, JsonElement attributes)
    {
        switch (r.Key)
        {
            case SearchFields.SupportsLightRain:
            {
                var waterproof = Bool(attributes, "waterproof");
                var resistant = Bool(attributes, "water_resistant");
                if (waterproof == true && resistant == false) return Evaluation.Conflict; // B-08: invalid combination
                if (waterproof == true || resistant == true) return Evaluation.Match;
                if (waterproof == false && resistant == false) return Evaluation.Mismatch;
                return Evaluation.Missing;
            }
            case SearchFields.SupportsLaptopInches:
            {
                var compartment = Bool(attributes, "laptop_compartment");
                var max = Number(attributes, "max_laptop_inches");
                if (compartment == false && max is not null) return Evaluation.Conflict;
                if (compartment == false) return Evaluation.Mismatch;
                if (compartment == true && max is { } m) return Evaluation.Of(m >= r.Value.AsDecimal());
                return Evaluation.Missing;
            }
            case SearchFields.SupportsSeason:
            {
                if (attributes.ValueKind != JsonValueKind.Object || !attributes.TryGetProperty("season", out var season)) return Evaluation.Missing;
                if (season.ValueKind != JsonValueKind.Array) return Evaluation.Invalid;
                var list = season.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()).ToList();
                return Evaluation.Of(list.Contains((string)r.Value.Value!) || list.Contains("all_season"));
            }
            default:
                return new Evaluation(TruthStatuses.Unknown, "unsupported_rule");
        }
    }
}
