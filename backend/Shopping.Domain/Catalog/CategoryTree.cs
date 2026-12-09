using Shopping.Domain.Common;

namespace Shopping.Domain.Catalog;

/// <summary>
/// In-memory view of the whole category hierarchy (the catalog keeps it deliberately small).
/// Pure rules: ancestry, descendants, cycle prevention, effective visibility and inherited
/// size systems. Every walk is cycle-safe, so corrupt data fails loudly instead of looping.
/// </summary>
public sealed class CategoryTree
{
    private readonly Dictionary<long, Category> _byId;
    private readonly ILookup<long, Category> _children;

    public CategoryTree(IEnumerable<Category> categories)
    {
        _byId = categories.ToDictionary(c => c.Id);
        _children = _byId.Values.Where(c => c.ParentId is not null).ToLookup(c => c.ParentId!.Value);
    }

    public IReadOnlyCollection<Category> All => _byId.Values;

    public Category Get(long id) =>
        _byId.TryGetValue(id, out var c) ? c : throw new DomainRuleException("category_not_found", $"Category {id} does not exist.");

    /// <summary>The category itself first, then its parent, up to the root.</summary>
    public IReadOnlyList<Category> SelfAndAncestors(long id)
    {
        var chain = new List<Category>();
        var seen = new HashSet<long>();
        long? current = id;
        while (current is not null)
        {
            if (!seen.Add(current.Value))
                throw new DomainRuleException("category_cycle", $"Category hierarchy contains a cycle at {current}.");
            var category = Get(current.Value);
            chain.Add(category);
            current = category.ParentId;
        }
        return chain;
    }

    /// <summary>The category and every descendant (structural; ignores the active flag).</summary>
    public IReadOnlyList<long> SelfAndDescendants(long id)
    {
        Get(id);
        var result = new List<long>();
        var seen = new HashSet<long>();
        var stack = new Stack<long>([id]);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!seen.Add(current)) throw new DomainRuleException("category_cycle", "Category hierarchy contains a cycle.");
            result.Add(current);
            foreach (var child in _children[current]) stack.Push(child.Id);
        }
        return result;
    }

    /// <summary>Visible for navigation/recommendation only if it AND every ancestor are active.</summary>
    public bool IsEffectivelyActive(long id) => SelfAndAncestors(id).All(c => c.IsActive);

    /// <summary>Nearest explicit setting up the chain; a root without one allows no sizes.</summary>
    public IReadOnlyList<string> AllowedSizeSystems(long id) =>
        SelfAndAncestors(id).Select(c => c.AllowedSizeSystems).FirstOrDefault(s => s is not null) ?? [];

    /// <summary>Hebrew breadcrumb from the root, e.g. "תיקים > תיקי גב".</summary>
    public string Path(long id) => string.Join(" > ", SelfAndAncestors(id).Reverse().Select(c => c.NameHe));

    /// <summary>
    /// Rejects self-parenting, moving under a missing parent, and indirect cycles
    /// (moving a category under one of its own descendants).
    /// </summary>
    public void EnsureCanMove(long id, long? newParentId)
    {
        Get(id);
        if (newParentId is null) return;
        if (newParentId == id)
            throw new DomainRuleException("category_cycle", "A category cannot be its own parent.");
        Get(newParentId.Value);
        if (SelfAndDescendants(id).Contains(newParentId.Value))
            throw new DomainRuleException("category_cycle", "A category cannot be moved under one of its own descendants.");
    }
}
