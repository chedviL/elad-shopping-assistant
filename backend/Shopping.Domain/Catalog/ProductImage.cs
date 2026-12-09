namespace Shopping.Domain.Catalog;

/// <summary>
/// Image metadata only. The binary lives in object storage (Google Cloud Storage later);
/// <see cref="StorageKey"/> is a relative key, and the public URL is built by Infrastructure from
/// configuration. A color-specific image (ColorId set) must use a color that one of the product's
/// variants has. Images are not duplicated per size.
/// </summary>
public sealed class ProductImage
{
    public const int AltTextMaxLength = 200;

    public long Id { get; private set; }
    public long ProductId { get; private set; }
    public long? ColorId { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string AltText { get; private set; } = string.Empty;
    public int DisplayOrder { get; private set; }
    public bool IsPrimary { get; private set; }

    private ProductImage() { } // EF Core

    internal ProductImage(string storageKey, long? colorId, string altText, int displayOrder, bool isPrimary)
    {
        StorageKey = CatalogFormats.StorageKey(storageKey);
        ColorId = colorId;
        AltText = CatalogFormats.RequiredText(altText, "Image alt text", AltTextMaxLength);
        DisplayOrder = CatalogFormats.NonNegative(displayOrder, "Display order", "invalid_display_order");
        IsPrimary = isPrimary;
    }
}

/// <summary>
/// Deterministic, predictable image selection. Ordering is always (DisplayOrder, Id).
/// Missing images are a normal state (an empty result / null), never an error.
/// </summary>
public static class ProductImageSelection
{
    public static IReadOnlyList<ProductImage> Ordered(IEnumerable<ProductImage> images) =>
        images.OrderBy(i => i.DisplayOrder).ThenBy(i => i.Id).ToList();

    /// <summary>Primary image; else the first general (color-less) image; else the first image; else null.</summary>
    public static ProductImage? Main(IEnumerable<ProductImage> images)
    {
        var ordered = Ordered(images);
        return ordered.FirstOrDefault(i => i.IsPrimary)
            ?? ordered.FirstOrDefault(i => i.ColorId is null)
            ?? ordered.FirstOrDefault();
    }

    /// <summary>
    /// Images to show for a chosen color: that color's images if any exist; otherwise the general
    /// (color-less) images. Images of OTHER colors are never shown as a fallback, because they
    /// would misrepresent the chosen variant.
    /// </summary>
    public static IReadOnlyList<ProductImage> ForColor(IEnumerable<ProductImage> images, long? colorId)
    {
        var ordered = Ordered(images);
        if (colorId is not null)
        {
            var specific = ordered.Where(i => i.ColorId == colorId).ToList();
            if (specific.Count > 0) return specific;
        }
        return ordered.Where(i => i.ColorId is null).ToList();
    }
}
