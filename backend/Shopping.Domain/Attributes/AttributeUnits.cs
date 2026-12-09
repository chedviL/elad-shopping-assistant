using Shopping.Domain.Common;

namespace Shopping.Domain.Attributes;

/// <summary>
/// Closed list of measurement units for numeric attributes (contract v2.1). A unit is a stable code
/// stored with the definition; the Hebrew label is used only for display and search text.
/// Adding a unit is a deliberate change (code + CHECK constraint), never something a model can invent.
/// </summary>
public static class AttributeUnits
{
    public const string Centimeter = "cm";
    public const string Liter = "l";
    public const string Gram = "g";
    public const string Inch = "in";

    private static readonly IReadOnlyDictionary<string, string> HebrewLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Centimeter] = "ס\u05F4מ",
        [Liter] = "ליטר",
        [Gram] = "גרם",
        [Inch] = "אינץ'",
    };

    public static readonly IReadOnlyList<string> All = [Centimeter, Liter, Gram, Inch];

    public static bool IsSupported(string unit) => HebrewLabels.ContainsKey(unit);

    /// <summary>Hebrew display label of a supported unit.</summary>
    public static string LabelHe(string unit) =>
        HebrewLabels.TryGetValue(unit, out var label)
            ? label
            : throw new DomainRuleException("unsupported_unit", $"Unknown unit '{unit}'. Supported: {string.Join(", ", All)}.");
}
