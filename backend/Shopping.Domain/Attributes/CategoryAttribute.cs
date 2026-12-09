using Shopping.Domain.Catalog;

namespace Shopping.Domain.Attributes;

/// <summary>
/// Makes an attribute applicable to a category and to all of its descendants
/// (resolution rules: <see cref="AttributeInheritance"/>).
/// </summary>
public sealed class CategoryAttribute
{
    public long CategoryId { get; private set; }
    public long AttributeId { get; private set; }
    public bool IsRequired { get; private set; }
    public int DisplayOrder { get; private set; }

    private CategoryAttribute() { } // EF Core

    public CategoryAttribute(long categoryId, long attributeId, bool isRequired, int displayOrder)
    {
        CategoryId = categoryId;
        AttributeId = attributeId;
        Update(isRequired, displayOrder);
    }

    public void Update(bool isRequired, int displayOrder)
    {
        IsRequired = isRequired;
        DisplayOrder = CatalogFormats.NonNegative(displayOrder, "Display order", "invalid_display_order");
    }
}
