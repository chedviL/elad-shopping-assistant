using System.Text;
using System.Text.RegularExpressions;
using Shopping.Domain.Common;

namespace Shopping.Domain.Catalog;

/// <summary>
/// Formats of stable identifiers and validated scalar values. The same patterns are enforced by
/// PostgreSQL CHECK constraints (see Infrastructure configurations), so data written outside the
/// application cannot bypass them.
/// </summary>
public static partial class CatalogFormats
{
    public const int SlugMaxLength = 64;
    public const int CodeMaxLength = 40;
    public const int SkuMaxLength = 40;
    public const int StorageKeyMaxLength = 300;

    /// <summary>Largest value numeric(12,2) can hold.</summary>
    public const decimal MaxMoney = 9_999_999_999.99m;

    // Kept identical to the SQL CHECK expressions in Infrastructure.
    public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*$";
    public const string CodePattern = "^[a-z][a-z0-9_]*$";
    public const string SkuPattern = "^[A-Z0-9]+(-[A-Z0-9]+)*$";
    public const string HexColorPattern = "^#[0-9A-F]{6}$";

    [GeneratedRegex(SlugPattern)] private static partial Regex SlugRegex();
    [GeneratedRegex(CodePattern)] private static partial Regex CodeRegex();
    [GeneratedRegex(SkuPattern)] private static partial Regex SkuRegex();
    [GeneratedRegex(HexColorPattern)] private static partial Regex HexColorRegex();
    [GeneratedRegex("^[a-z0-9][a-z0-9/_.-]*$")] private static partial Regex StorageKeyRegex();
    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();

    /// <summary>Lowercase kebab-case, e.g. <c>running-shoes</c>.</summary>
    public static string Slug(string? value, string field)
    {
        var v = (value ?? string.Empty).Trim();
        if (v.Length is 0 or > SlugMaxLength || !SlugRegex().IsMatch(v))
            throw new DomainRuleException("invalid_slug", $"{field} must be lowercase kebab-case, 1..{SlugMaxLength} characters.");
        return v;
    }

    /// <summary>Lowercase snake_case code, e.g. <c>light_blue</c>, <c>footwear_eu</c>, <c>capacity_liters</c>.</summary>
    public static string Code(string? value, string field)
    {
        var v = (value ?? string.Empty).Trim();
        if (v.Length is 0 or > CodeMaxLength || !CodeRegex().IsMatch(v))
            throw new DomainRuleException("invalid_code", $"{field} must be lowercase snake_case, 1..{CodeMaxLength} characters.");
        return v;
    }

    /// <summary>Uppercase SKU, e.g. <c>SHOE-CR-BLK-38</c>. Input is normalized to upper case.</summary>
    public static string Sku(string? value)
    {
        var v = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (v.Length is 0 or > SkuMaxLength || !SkuRegex().IsMatch(v))
            throw new DomainRuleException("invalid_sku", $"SKU must be uppercase letters/digits separated by '-', 1..{SkuMaxLength} characters.");
        return v;
    }

    /// <summary><c>#RRGGBB</c>, normalized to upper case.</summary>
    public static string HexColor(string? value)
    {
        var v = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (!HexColorRegex().IsMatch(v))
            throw new DomainRuleException("invalid_hex_color", "Hex color must have the form #RRGGBB.");
        return v;
    }

    /// <summary>
    /// Relative object key inside the image store (e.g. <c>catalog/products/x/main.webp</c>).
    /// Never a URL: the bucket/base URL is deployment configuration, not catalog data.
    /// </summary>
    public static string StorageKey(string? value)
    {
        var v = (value ?? string.Empty).Trim();
        if (v.Length is 0 or > StorageKeyMaxLength || !StorageKeyRegex().IsMatch(v)
            || v.Contains("..", StringComparison.Ordinal) || v.Contains("//", StringComparison.Ordinal) || v.EndsWith('/'))
            throw new DomainRuleException("invalid_storage_key",
                "Storage key must be a relative lowercase object path (no scheme, host, '..' or leading '/').");
        return v;
    }

    /// <summary>Trimmed, Unicode-normalized (NFC), internal whitespace collapsed, non-empty, bounded.</summary>
    public static string RequiredText(string? value, string field, int maxLength)
    {
        var v = NormalizeText(value);
        if (v.Length == 0 || v.Length > maxLength)
            throw new DomainRuleException("invalid_text", $"{field} is required and must be at most {maxLength} characters.");
        return v;
    }

    public static string? OptionalText(string? value, string field, int maxLength)
    {
        var v = NormalizeText(value);
        if (v.Length == 0) return null;
        if (v.Length > maxLength)
            throw new DomainRuleException("invalid_text", $"{field} must be at most {maxLength} characters.");
        return v;
    }

    /// <summary>Positive ILS amount with at most two decimals that fits numeric(12,2). Never float.</summary>
    public static decimal Money(decimal value, string field)
    {
        if (value <= 0 || value > MaxMoney || decimal.Round(value, 2) != value)
            throw new DomainRuleException("invalid_price", $"{field} must be positive, with at most 2 decimals.");
        return value;
    }

    public static int NonNegative(int value, string field, string code)
    {
        if (value < 0) throw new DomainRuleException(code, $"{field} cannot be negative.");
        return value;
    }

    private static string NormalizeText(string? value) =>
        Whitespace().Replace((value ?? string.Empty).Normalize(NormalizationForm.FormC), " ").Trim();
}
