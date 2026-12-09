using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;

namespace Shopping.Application.Search;

/// <summary>
/// Deterministic builder of the semantic document for one product. No LLM involved.
///
/// Included (stable meaning): name, primary category path, additional category names, description,
/// and active SEARCHABLE attributes in registry display order.
/// Excluded (volatile or not semantic): price, sale price, stock, variant colors/sizes, ratings,
/// active flags. Therefore price/stock changes never change the hash and never trigger re-embedding.
/// Missing attributes are simply absent (unknown is never written as "no").
///
/// <see cref="Version"/> is part of the hash: changing the format = bump the version = every
/// document becomes pending via <see cref="SearchDocumentService.RebuildAllAsync"/>.
/// </summary>
public static class SearchDocumentBuilder
{
    public const string Version = "catalog-doc-v2";

    public static (string Text, string ContentHash) Build(Product product, CatalogSnapshot snapshot)
    {
        var lines = new List<string>
        {
            $"שם: {product.NameHe}",
            $"קטגוריה: {snapshot.Tree.Path(product.PrimaryCategoryId)}",
        };

        var additional = product.AdditionalCategories
            .Select(c => snapshot.Tree.Get(c.CategoryId).NameHe)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (additional.Count > 0) lines.Add($"קטגוריות נוספות: {string.Join(", ", additional)}");

        lines.Add($"תיאור: {product.DescriptionHe}");

        foreach (var attribute in snapshot.EffectiveAttributes(product.PrimaryCategoryId))
        {
            var definition = attribute.Definition;
            if (!definition.IsSearchable) continue;
            var value = product.Attributes.Get(definition.Key);
            if (value is null) continue; // unknown stays unknown
            lines.Add($"{definition.LabelHe}: {Render(definition, value)}");
        }

        var text = string.Join("\n", lines);
        return (text, Hash(text));
    }

    /// <summary>SHA-256 over the builder version and the canonical text, lowercase hex.</summary>
    public static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Version + "\n" + text)));

    private static string Render(AttributeDefinition definition, AttributeValue value) => definition.DataType switch
    {
        AttributeDataType.Boolean => value.Boolean ? "כן" : "לא",
        AttributeDataType.Integer or AttributeDataType.Decimal =>
            value.Number.ToString(CultureInfo.InvariantCulture) + (definition.Unit is null ? string.Empty : " " + AttributeUnits.LabelHe(definition.Unit)),
        AttributeDataType.Enum => definition.LabelFor(value.Text!),
        AttributeDataType.EnumList => string.Join(", ",
            definition.AllowedValues!.Where(a => value.TextList!.Contains(a.Value)).Select(a => a.LabelHe)),
        _ => value.Text!,
    };
}
