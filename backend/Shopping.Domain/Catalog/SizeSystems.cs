using Shopping.Domain.Common;

namespace Shopping.Domain.Catalog;

/// <summary>
/// Explicitly supported size systems. The same label can mean different things in different
/// systems ("38" clothing_eu vs "38" footwear_eu), so a size is always (system, label).
/// There is no automatic conversion between systems. Adding a system is a deliberate change
/// (code + CHECK constraint), never something a model can invent.
/// </summary>
public static class SizeSystems
{
    public const string ClothingAlpha = "clothing_alpha"; // XS, S, M, L, XL
    public const string ClothingEu = "clothing_eu";       // 36, 38, 40 ...
    public const string FootwearEu = "footwear_eu";       // 36, 37, 38 ...
    public const string KidsEu = "kids_eu";               // 92, 98, 104 ... 164 (height in cm)

    public static readonly IReadOnlyList<string> All = [ClothingAlpha, ClothingEu, FootwearEu, KidsEu];

    public static string Validate(string? value)
    {
        var v = (value ?? string.Empty).Trim();
        if (!All.Contains(v))
            throw new DomainRuleException("invalid_size_system", $"Unknown size system '{v}'. Supported: {string.Join(", ", All)}.");
        return v;
    }
}
