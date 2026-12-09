using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;

namespace Shopping.Application.Catalog;

public sealed record CatalogProblem(string Code, string Message);

/// <summary>
/// The single place that decides whether a product is valid against the CURRENT catalog rules:
/// attributes (registry + primary-category inheritance) and size-system suitability.
/// Used after any change to a product AND after any change to the rules a product depends on
/// (category move, registry/link change), so catalog changes cannot silently create invalid products.
/// </summary>
public static class CatalogConsistency
{
    public static IReadOnlyList<CatalogProblem> Check(Product product, CatalogSnapshot snapshot)
    {
        var problems = new List<CatalogProblem>();

        var effective = snapshot.EffectiveAttributes(product.PrimaryCategoryId);
        problems.AddRange(AttributeValidator
            .Validate(product.Attributes, snapshot.DefinitionsByKey, effective, requireComplete: product.IsActive)
            .Select(v => new CatalogProblem(v.Code, $"{v.Key}: {v.Message}")));

        var allowed = snapshot.Tree.AllowedSizeSystems(product.PrimaryCategoryId);
        foreach (var system in product.Variants.Select(v => v.Size?.SizeSystem).OfType<string>().Distinct())
        {
            if (!allowed.Contains(system))
                problems.Add(new CatalogProblem("size_system_not_allowed",
                    $"Size system '{system}' is not allowed for the primary category (allowed: {Describe(allowed)})."));
        }

        return problems;
    }

    /// <summary>Throws with the FIRST problem's code (callers/tests rely on it) and all problems in the message.</summary>
    public static void EnsureValid(Product product, CatalogSnapshot snapshot)
    {
        var problems = Check(product, snapshot);
        if (problems.Count > 0)
            throw new DomainRuleException(problems[0].Code,
                $"Product '{product.Slug}' is invalid: " + string.Join("; ", problems.Select(p => $"{p.Code} {p.Message}")));
    }

    /// <summary>For catalog-wide changes: rejects the change if ANY affected product would become invalid.</summary>
    public static void EnsureStillValid(IEnumerable<Product> products, CatalogSnapshot snapshot)
    {
        var broken = products
            .Select(p => (p.Slug, Problems: Check(p, snapshot)))
            .Where(x => x.Problems.Count > 0)
            .ToList();
        if (broken.Count > 0)
            throw new DomainRuleException("change_would_invalidate_products",
                "The change would make existing products invalid: "
                + string.Join("; ", broken.Select(b => $"{b.Slug} → {string.Join(", ", b.Problems.Select(p => p.Code))}")));
    }

    private static string Describe(IReadOnlyList<string> systems) => systems.Count == 0 ? "none" : string.Join(", ", systems);
}
