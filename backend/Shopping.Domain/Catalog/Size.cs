namespace Shopping.Domain.Catalog;

/// <summary>A size within one size system. Ordering is by <see cref="SortOrder"/>, never by label text.</summary>
public sealed class Size
{
    public const int LabelMaxLength = 16;

    public long Id { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string SizeSystem { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }

    private Size() { } // EF Core

    public Size(string sizeSystem, string label, int sortOrder)
    {
        SizeSystem = SizeSystems.Validate(sizeSystem);
        Label = CatalogFormats.RequiredText(label, "Size label", LabelMaxLength).ToUpperInvariant();
        SortOrder = CatalogFormats.NonNegative(sortOrder, "Size sort order", "invalid_sort_order");
    }
}
