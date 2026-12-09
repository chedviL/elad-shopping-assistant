using Shopping.Domain.Catalog;

namespace Shopping.Domain.Attributes;

/// <summary>An attribute as it applies to one category after inheritance has been resolved.</summary>
public sealed record EffectiveAttribute(AttributeDefinition Definition, bool IsRequired, int DisplayOrder, long DeclaringCategoryId);

/// <summary>
/// Resolves which attributes apply to a category.
///
/// Rules (deterministic, documented in docs/DATABASE.md):
/// 1. Applicable = attributes linked to the category or ANY of its ancestors.
/// 2. Definitions are global (one key = one meaning), so there are no type conflicts to merge.
///    When the same attribute is linked at several levels:
///    - IsRequired is OR-ed: a descendant can tighten an inherited requirement but never weaken it.
///    - DisplayOrder (and DeclaringCategoryId) come from the NEAREST link (the most specific category).
/// 3. Only the product's PRIMARY category chain is used. Additional catalog categories never add
///    attributes or requirements.
/// 4. Inactive definitions are excluded (deactivation is only allowed when unused and unassigned).
/// 5. Output order: DisplayOrder, then key (ordinal).
/// </summary>
public static class AttributeInheritance
{
    public static IReadOnlyList<EffectiveAttribute> Resolve(
        CategoryTree tree,
        long categoryId,
        IEnumerable<CategoryAttribute> links,
        IReadOnlyDictionary<long, AttributeDefinition> definitionsById)
    {
        var chain = tree.SelfAndAncestors(categoryId); // nearest first
        var depth = chain.Select((c, i) => (c.Id, i)).ToDictionary(x => x.Id, x => x.i);

        return links
            .Where(l => depth.ContainsKey(l.CategoryId))
            .GroupBy(l => l.AttributeId)
            .Select(g =>
            {
                var nearest = g.MinBy(l => depth[l.CategoryId])!;
                return new EffectiveAttribute(
                    definitionsById[g.Key],
                    g.Any(l => l.IsRequired),
                    nearest.DisplayOrder,
                    nearest.CategoryId);
            })
            .Where(e => e.Definition.IsActive)
            .OrderBy(e => e.DisplayOrder)
            .ThenBy(e => e.Definition.Key, StringComparer.Ordinal)
            .ToList();
    }
}
