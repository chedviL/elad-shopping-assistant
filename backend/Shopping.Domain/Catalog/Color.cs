namespace Shopping.Domain.Catalog;

/// <summary>
/// An exact color (e.g. <c>navy</c>) and the broader family it belongs to (e.g. <c>blue</c>).
/// Exact-color and family matching are different questions: "navy" matches only navy,
/// "blue family" matches navy, light_blue, ... Codes are stable contract identifiers.
/// </summary>
public sealed class Color
{
    public const int NameMaxLength = 50;

    public long Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string NameHe { get; private set; } = string.Empty;
    public string ColorFamily { get; private set; } = string.Empty;
    public string HexCode { get; private set; } = string.Empty;

    private Color() { } // EF Core

    public Color(string code, string nameHe, string colorFamily, string hexCode)
    {
        Code = CatalogFormats.Code(code, "Color code");
        NameHe = CatalogFormats.RequiredText(nameHe, "Color name", NameMaxLength);
        ColorFamily = CatalogFormats.Code(colorFamily, "Color family");
        HexCode = CatalogFormats.HexColor(hexCode);
    }
}
