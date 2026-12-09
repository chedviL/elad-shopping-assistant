using System.Text.Json;
using Shopping.Application.Catalog.Import;

namespace Shopping.CatalogTool.Validation;

/// <summary>A product from a products file with typed access to its attribute JSON.</summary>
internal sealed class ProductView
{
    public ProductView(ProductImport data, string file, int index, RegistryIndex registry)
    {
        Data = data;
        File = file;
        Index = index;
        if (data.Attributes.ValueKind == JsonValueKind.Object)
            foreach (var p in data.Attributes.EnumerateObject()) Attrs[p.Name] = p.Value;
        Audience = List("target_audience");
        AudienceCode = AudienceCodeOf(Audience);
        Root = registry.Categories.ContainsKey(data.PrimaryCategorySlug) ? registry.Root(data.PrimaryCategorySlug) : "?";
    }

    public ProductImport Data { get; }
    public string File { get; }
    public int Index { get; }
    public string Path => $"$.products[{Index}]";
    public string Slug => Data.Slug;
    public string Leaf => Data.PrimaryCategorySlug;
    public string Root { get; }
    public Dictionary<string, JsonElement> Attrs { get; } = new(StringComparer.Ordinal);
    public IReadOnlyList<string> Audience { get; }

    /// <summary>W, M, U (women+men), G, B, K (girls+boys) or MIXED (adults with kids).</summary>
    public string AudienceCode { get; }

    public bool IsKid => Audience.Count > 0 && Audience.All(a => a is "girls" or "boys");
    public IReadOnlyList<VariantImport> Variants => Data.Variants ?? [];
    public IReadOnlyList<ImageImport> Images => Data.Images ?? [];
    public IReadOnlyList<string> Additional => Data.AdditionalCategorySlugs ?? [];
    public IReadOnlyList<string> ColorCodes => Variants.Select(v => v.ColorCode).OfType<string>().Distinct().ToList();

    /// <summary>Set by B-07: the modest conditions that fail (null = leaf where modest does not apply).</summary>
    public List<string>? ModestFailures { get; set; }

    public string? Text(string key) => Attrs.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public bool? Bool(string key) => Attrs.TryGetValue(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
        ? v.GetBoolean() : null;

    public decimal? Number(string key) => Attrs.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d)
        ? d : null;

    public IReadOnlyList<string> List(string key) => Attrs.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.Array
        ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
        : [];

    public static string AudienceCodeOf(IReadOnlyList<string> audience) =>
        string.Join("+", audience.Order(StringComparer.Ordinal)) switch
        {
            "women" => "W",
            "men" => "M",
            "men+women" => "U",
            "girls" => "G",
            "boys" => "B",
            "boys+girls" => "K",
            _ => "MIXED",
        };
}
