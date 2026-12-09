using System.Text.Json;
using Shopping.Application.Catalog.Import;

namespace Shopping.CatalogTool.Validation;

/// <summary>
/// The contract tables the validator needs that are not import data. Generated, never hand-edited:
/// scripts/catalog/generate_registry.py writes catalog-rules.json next to catalog-registry.json.
/// </summary>
public sealed record CatalogRules(
    int RulesVersion,
    string ContractVersion,
    string ContractSha256Lf,
    IReadOnlyDictionary<string, string> LeafCodes,
    IReadOnlyList<string> Collections,
    IReadOnlyDictionary<string, string> ColorSkuAbbr,
    IReadOnlyList<string> ColorFamilies,
    IReadOnlyDictionary<string, BrandRule> Brands,
    IReadOnlyDictionary<string, int[]> TierBandsPercent,
    IReadOnlyDictionary<string, PriceRule> Prices,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Distribution,
    CollectionTargets CollectionTargets,
    IReadOnlyDictionary<string, string> Roots)
{
    public static CatalogRules Parse(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize<CatalogRules>(json, CatalogImportJson.Options)
        ?? throw new InvalidDataException("catalog-rules.json is empty.");
}

public sealed record BrandRule(string LabelHe, string Tier, IReadOnlyList<string> Leaves, IReadOnlyList<string> Audiences, int[] TargetProducts);

/// <summary>Leaf price ranges in ₪ as [min, max] decimal strings; null = no products for that audience group.</summary>
public sealed record PriceRule(string[]? Adult, string[]? Kids);

public sealed record CollectionTargets(int[] ProductsInAtLeastOne, IReadOnlyDictionary<string, int> MinimumPerCollection, int ProductsInAtLeastTwo);
