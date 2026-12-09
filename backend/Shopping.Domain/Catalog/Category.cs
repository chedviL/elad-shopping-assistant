using Shopping.Domain.Common;

namespace Shopping.Domain.Catalog;

/// <summary>
/// A node in the single category hierarchy (no separate subcategory table).
/// Hierarchy-wide rules (cycles, effective visibility, inheritance) live in <see cref="CategoryTree"/>.
/// </summary>
public sealed class Category
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 1000;

    public long Id { get; private set; }
    public long? ParentId { get; private set; }
    public string Slug { get; private set; } = string.Empty;
    public string NameHe { get; private set; } = string.Empty;
    public string? DescriptionHe { get; private set; }
    public int DisplayOrder { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>
    /// Size systems products whose PRIMARY category is this one (or a descendant that does not
    /// override it) may use. NULL = inherit from the parent; empty = sizes not allowed.
    /// A root with NULL allows no sizes.
    /// </summary>
    public string[]? AllowedSizeSystems { get; private set; }

    private Category() { } // EF Core

    public Category(string slug, string nameHe, string? descriptionHe, int displayOrder, long? parentId,
        IEnumerable<string>? allowedSizeSystems, bool isActive)
    {
        Slug = CatalogFormats.Slug(slug, "Category slug");
        Rename(nameHe);
        SetDescription(descriptionHe);
        SetDisplayOrder(displayOrder);
        ParentId = parentId;
        SetAllowedSizeSystems(allowedSizeSystems);
        IsActive = isActive;
    }

    public void Rename(string nameHe) => NameHe = CatalogFormats.RequiredText(nameHe, "Category name", NameMaxLength);

    public void SetDescription(string? descriptionHe) =>
        DescriptionHe = CatalogFormats.OptionalText(descriptionHe, "Category description", DescriptionMaxLength);

    public void SetDisplayOrder(int displayOrder) =>
        DisplayOrder = CatalogFormats.NonNegative(displayOrder, "Display order", "invalid_display_order");

    public void SetActive(bool isActive) => IsActive = isActive;

    public void SetAllowedSizeSystems(IEnumerable<string>? systems) =>
        AllowedSizeSystems = systems?.Select(SizeSystems.Validate).Distinct().Order(StringComparer.Ordinal).ToArray();

    /// <summary>
    /// Changes the parent. Only self-parenting can be checked here; indirect cycles need the whole
    /// tree, so callers must go through <see cref="CategoryTree.EnsureCanMove"/> first.
    /// </summary>
    public void MoveTo(long? parentId)
    {
        if (parentId is not null && parentId == Id)
            throw new DomainRuleException("category_cycle", "A category cannot be its own parent.");
        ParentId = parentId;
    }
}
