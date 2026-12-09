using Shopping.Application.Catalog.Import;

namespace Shopping.CatalogTool.Validation;

/// <summary>Read-only lookups over the registry file: tree, attribute inheritance, colors, sizes.</summary>
internal sealed class RegistryIndex
{
    public RegistryIndex(CatalogImportFile registry)
    {
        foreach (var c in registry.Categories ?? []) Categories.TryAdd(c.Slug, c);
        foreach (var a in registry.AttributeDefinitions ?? []) Definitions.TryAdd(a.Key, a);
        foreach (var c in registry.Colors ?? []) Colors.TryAdd(c.Code, c);
        foreach (var group in (registry.Sizes ?? []).GroupBy(s => s.SizeSystem))
            SizeOrder[group.Key] = group.OrderBy(s => s.SortOrder).Select(s => s.Label).ToList();
    }

    public Dictionary<string, CategoryImport> Categories { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, AttributeImport> Definitions { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ColorImport> Colors { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> SizeOrder { get; } = new(StringComparer.Ordinal);

    /// <summary>The category and its ancestors, leaf first. Stops on a cycle or an unknown parent.</summary>
    public List<string> Chain(string slug)
    {
        var chain = new List<string>();
        for (var current = slug; current is not null && Categories.TryGetValue(current, out var c) && !chain.Contains(current); current = c.ParentSlug)
            chain.Add(current);
        return chain;
    }

    public string Root(string slug) => Chain(slug).LastOrDefault() ?? slug;

    public HashSet<string> Subtree(string slug)
    {
        var result = new HashSet<string>(StringComparer.Ordinal) { slug };
        bool added;
        do
        {
            added = false;
            foreach (var c in Categories.Values)
                if (c.ParentSlug is not null && result.Contains(c.ParentSlug) && result.Add(c.Slug)) added = true;
        } while (added);
        return result;
    }

    public bool Visible(string slug) => Chain(slug).All(s => Categories[s].IsActive);

    /// <summary>Attributes assigned anywhere on the chain; required if required anywhere.</summary>
    public Dictionary<string, bool> ChainAttributes(string slug)
    {
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var s in Chain(slug))
            foreach (var link in Categories[s].Attributes ?? [])
                result[link.Key] = result.GetValueOrDefault(link.Key) || link.IsRequired;
        return result;
    }

    /// <summary>The nearest explicit allowedSizeSystems on the chain; a root with null allows none.</summary>
    public IReadOnlyList<string> AllowedSizeSystems(string slug)
    {
        foreach (var s in Chain(slug))
            if (Categories[s].AllowedSizeSystems is { } systems) return systems;
        return [];
    }
}
