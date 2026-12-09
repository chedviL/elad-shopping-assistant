using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;

namespace Shopping.Application.Catalog;

/// <summary>
/// The catalog "rules" data needed to validate products: hierarchy, registry, category links,
/// colors and sizes. Loaded once per write operation (the catalog keeps these sets small).
/// Lookups are by stable codes, never by translated names.
/// </summary>
public sealed class CatalogSnapshot
{
    public CatalogSnapshot(
        IReadOnlyList<Category> categories,
        IReadOnlyList<AttributeDefinition> definitions,
        IReadOnlyList<CategoryAttribute> links,
        IReadOnlyList<Color> colors,
        IReadOnlyList<Size> sizes)
    {
        Categories = categories.ToList();
        Definitions = definitions.ToList();
        Links = links.ToList();
        Colors = colors.ToList();
        Sizes = sizes.ToList();
        Tree = new CategoryTree(Categories);
    }

    public List<Category> Categories { get; }
    public List<AttributeDefinition> Definitions { get; }

    /// <summary>Mutable so a use case can apply a change in memory and re-validate before saving.</summary>
    public List<CategoryAttribute> Links { get; }

    public List<Color> Colors { get; }
    public List<Size> Sizes { get; }
    public CategoryTree Tree { get; private set; }

    public IReadOnlyDictionary<string, AttributeDefinition> DefinitionsByKey =>
        Definitions.ToDictionary(d => d.Key, StringComparer.Ordinal);

    public IReadOnlyDictionary<long, AttributeDefinition> DefinitionsById => Definitions.ToDictionary(d => d.Id);

    /// <summary>Call after changing a parent in memory so hierarchy rules see the new shape.</summary>
    public void RebuildTree() => Tree = new CategoryTree(Categories);

    public void AddCategory(Category category)
    {
        Categories.Add(category);
        RebuildTree();
    }

    public IReadOnlyList<EffectiveAttribute> EffectiveAttributes(long categoryId) =>
        AttributeInheritance.Resolve(Tree, categoryId, Links, DefinitionsById);

    public Category RequireCategory(string slug) =>
        Categories.FirstOrDefault(c => c.Slug == slug?.Trim())
        ?? throw new DomainRuleException("category_not_found", $"Category '{slug}' does not exist.");

    public AttributeDefinition RequireDefinition(string key) =>
        Definitions.FirstOrDefault(d => d.Key == key?.Trim())
        ?? throw new DomainRuleException("unknown_attribute", $"Attribute '{key}' is not defined in the registry.");

    public Color RequireColor(string code) =>
        Colors.FirstOrDefault(c => c.Code == code?.Trim())
        ?? throw new DomainRuleException("color_not_found", $"Color '{code}' does not exist.");

    public Size RequireSize(string sizeSystem, string label)
    {
        var system = SizeSystems.Validate(sizeSystem);
        var normalized = (label ?? string.Empty).Trim().ToUpperInvariant();
        return Sizes.FirstOrDefault(s => s.SizeSystem == system && s.Label == normalized)
            ?? throw new DomainRuleException("size_not_found", $"Size '{normalized}' does not exist in {system}.");
    }
}
