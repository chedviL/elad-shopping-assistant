using Shopping.Domain.Attributes;
using Shopping.Domain.Common;

namespace Shopping.Domain.Catalog;

/// <summary>Additional (discovery/navigation) category membership. Never the primary category.</summary>
public sealed class ProductCategory
{
    public long ProductId { get; private set; }
    public long CategoryId { get; private set; }

    private ProductCategory() { } // EF Core

    internal ProductCategory(long categoryId) => CategoryId = categoryId;
}

/// <summary>
/// Product aggregate: shared descriptive data + typed dynamic attributes, with its SKUs (variants),
/// image metadata and additional categories. Holds no price or stock.
///
/// "Published" = <see cref="IsActive"/>. A published product always has at least one active variant
/// (enforced here) and a complete, valid attribute set for its primary category (enforced by
/// Application, which owns the registry lookups). Products are deactivated, never physically deleted.
///
/// Rules that need the whole catalog (category existence/visibility, size-system suitability,
/// SKU uniqueness across products, attribute registry) are checked by Application before calling in.
/// </summary>
public sealed class Product
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 4000;

    private readonly List<ProductVariant> _variants = [];
    private readonly List<ProductImage> _images = [];
    private readonly List<ProductCategory> _additionalCategories = [];

    public long Id { get; private set; }
    public string Slug { get; private set; } = string.Empty;
    public long PrimaryCategoryId { get; private set; }
    public string NameHe { get; private set; } = string.Empty;
    public string DescriptionHe { get; private set; } = string.Empty;
    public ProductAttributes Attributes { get; private set; } = ProductAttributes.Empty;
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<ProductVariant> Variants => _variants;
    public IReadOnlyList<ProductImage> Images => _images;
    public IReadOnlyList<ProductCategory> AdditionalCategories => _additionalCategories;

    private Product() { } // EF Core

    /// <summary>Creates an unpublished (inactive) product. Publish after adding variants.</summary>
    public Product(string slug, long primaryCategoryId, string nameHe, string descriptionHe, ProductAttributes attributes, DateTimeOffset now)
    {
        Slug = CatalogFormats.Slug(slug, "Product slug");
        PrimaryCategoryId = primaryCategoryId;
        Attributes = attributes;
        CreatedAt = now;
        UpdateDetails(nameHe, descriptionHe, now);
    }

    public void UpdateDetails(string nameHe, string descriptionHe, DateTimeOffset now)
    {
        NameHe = CatalogFormats.RequiredText(nameHe, "Product name", NameMaxLength);
        DescriptionHe = CatalogFormats.RequiredText(descriptionHe, "Product description", DescriptionMaxLength);
        UpdatedAt = now;
    }

    /// <summary>Application validates the values against the registry before calling this.</summary>
    public void SetAttributes(ProductAttributes attributes, DateTimeOffset now)
    {
        Attributes = attributes;
        UpdatedAt = now;
    }

    /// <summary>Application re-validates attributes and sizes against the new category before calling this.</summary>
    public void ChangePrimaryCategory(long categoryId, DateTimeOffset now)
    {
        if (_additionalCategories.Any(c => c.CategoryId == categoryId))
            throw new DomainRuleException("primary_category_duplicated",
                "The new primary category is already an additional category; remove that membership first.");
        PrimaryCategoryId = categoryId;
        UpdatedAt = now;
    }

    public void AddAdditionalCategory(long categoryId, DateTimeOffset now)
    {
        if (categoryId == PrimaryCategoryId)
            throw new DomainRuleException("primary_category_duplicated", "The primary category cannot also be an additional category.");
        if (_additionalCategories.Any(c => c.CategoryId == categoryId))
            throw new DomainRuleException("duplicate_category_membership", "The product already belongs to this category.");
        _additionalCategories.Add(new ProductCategory(categoryId));
        UpdatedAt = now;
    }

    public void RemoveAdditionalCategory(long categoryId, DateTimeOffset now)
    {
        var membership = _additionalCategories.FirstOrDefault(c => c.CategoryId == categoryId)
            ?? throw new DomainRuleException("category_membership_not_found", "The product does not belong to this additional category.");
        _additionalCategories.Remove(membership);
        UpdatedAt = now;
    }

    /// <summary>
    /// Adds a SKU. All variants of a product share the same "shape" (all have a color or none;
    /// all have a size or none) and sized variants share ONE size system. This keeps
    /// (product, color, size) unambiguous and prevents mixing e.g. EU and alpha sizes.
    /// </summary>
    public ProductVariant AddVariant(string sku, Color? color, Size? size, decimal price, decimal? salePrice,
        int stockQuantity, bool isActive, DateTimeOffset now)
    {
        var variant = new ProductVariant(sku, color, size, price, salePrice, stockQuantity, isActive, now);

        if (_variants.Any(v => v.Sku == variant.Sku))
            throw new DomainRuleException("duplicate_sku", $"SKU {variant.Sku} already exists on this product.");

        var first = _variants.FirstOrDefault();
        if (first is not null)
        {
            if ((first.ColorId is null) != (color is null) || (first.SizeId is null) != (size is null))
                throw new DomainRuleException("inconsistent_variant_dimensions",
                    "All variants of a product must consistently have (or not have) a color and a size.");
            var system = _variants.Select(v => v.Size?.SizeSystem).FirstOrDefault(s => s is not null);
            if (size is not null && system is not null && system != size.SizeSystem)
                throw new DomainRuleException("mixed_size_systems", "All sized variants of a product must use the same size system.");
        }

        if (_variants.Any(v => v.ColorId == color?.Id && v.SizeId == size?.Id))
            throw new DomainRuleException("duplicate_variant_combination",
                "A variant with the same color and size already exists (missing color/size counts as a value).");

        _variants.Add(variant);
        UpdatedAt = now;
        return variant;
    }

    public ProductVariant GetVariant(string sku)
    {
        var normalized = CatalogFormats.Sku(sku);
        return _variants.FirstOrDefault(v => v.Sku == normalized)
            ?? throw new DomainRuleException("variant_not_found", $"SKU {normalized} does not belong to this product.");
    }

    public void SetVariantActive(string sku, bool isActive, DateTimeOffset now)
    {
        var variant = GetVariant(sku);
        if (!isActive && IsActive && variant.IsActive && _variants.Count(v => v.IsActive) == 1)
            throw new DomainRuleException("last_active_variant",
                "A published product must keep at least one active variant; unpublish the product first.");
        variant.SetActive(isActive, now);
    }

    public ProductImage AddImage(string storageKey, long? colorId, string altText, int displayOrder, bool isPrimary)
    {
        if (colorId is not null && _variants.All(v => v.ColorId != colorId))
            throw new DomainRuleException("image_color_not_in_variants",
                "A color-specific image must use a color that one of the product's variants has.");
        if (isPrimary && _images.Any(i => i.IsPrimary))
            throw new DomainRuleException("multiple_primary_images", "A product can have at most one primary image.");

        var image = new ProductImage(storageKey, colorId, altText, displayOrder, isPrimary);
        if (_images.Any(i => i.StorageKey == image.StorageKey))
            throw new DomainRuleException("duplicate_storage_key", "This image is already attached to the product.");
        _images.Add(image);
        return image;
    }

    /// <summary>
    /// Publishes the product. Requires at least one active variant. Attribute completeness is
    /// checked by Application (it needs the registry) BEFORE this call.
    /// </summary>
    public void Publish(DateTimeOffset now)
    {
        if (!_variants.Any(v => v.IsActive))
            throw new DomainRuleException("product_without_active_variant", "A product needs at least one active variant before publication.");
        IsActive = true;
        UpdatedAt = now;
    }

    /// <summary>Removes the product from sale and recommendations; history and references stay intact.</summary>
    public void Unpublish(DateTimeOffset now)
    {
        IsActive = false;
        UpdatedAt = now;
    }
}
