using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using static Shopping.Tests.Unit.TestData;

namespace Shopping.Tests.Unit.Catalog;

public sealed class ProductImageSelectionTests
{
    private static Product WithImages(params (string Key, long? Color, int Order, bool Primary)[] images)
    {
        var product = new Product("p", 1, "מוצר", "תיאור", ProductAttributes.Empty, Now);
        product.AddVariant("SKU-1", NewColor(20, "black", "black"), null, 10m, null, 1, true, Now);
        product.AddVariant("SKU-2", NewColor(21, "white", "white"), null, 10m, null, 1, true, Now);
        var id = 100;
        foreach (var (key, color, order, primary) in images)
            product.AddImage(key, color, "alt", order, primary).WithId(id--); // ids deliberately descending
        return product;
    }

    [Fact]
    public void Ordering_is_deterministic_by_display_order_then_id()
    {
        var product = WithImages(("p/b.webp", null, 1, false), ("p/a.webp", null, 1, false), ("p/c.webp", null, 0, false));
        Assert.Equal(["p/c.webp", "p/a.webp", "p/b.webp"], ProductImageSelection.Ordered(product.Images).Select(i => i.StorageKey));
    }

    [Fact]
    public void Main_image_prefers_primary_then_first_general_image()
    {
        Assert.Equal("p/primary.webp", ProductImageSelection.Main(
            WithImages(("p/general.webp", null, 0, false), ("p/primary.webp", 20, 5, true)).Images)!.StorageKey);
        Assert.Equal("p/general.webp", ProductImageSelection.Main(
            WithImages(("p/black.webp", 20, 0, false), ("p/general.webp", null, 3, false)).Images)!.StorageKey);
        Assert.Null(ProductImageSelection.Main(WithImages().Images)); // no images: a normal state, not an error
    }

    [Fact]
    public void Color_gallery_falls_back_to_general_images_never_to_other_colors()
    {
        var product = WithImages(("p/general.webp", null, 0, true), ("p/black.webp", 20, 1, false));
        Assert.Equal(["p/black.webp"], ProductImageSelection.ForColor(product.Images, 20).Select(i => i.StorageKey));
        Assert.Equal(["p/general.webp"], ProductImageSelection.ForColor(product.Images, 21).Select(i => i.StorageKey));
        Assert.Empty(ProductImageSelection.ForColor(WithImages(("p/black.webp", 20, 0, false)).Images, 21));
    }
}
