using Shopping.Domain.Catalog;
using Shopping.Domain.Common;

namespace Shopping.Domain.Attributes;

/// <summary>One allowed value of an enum / enum_list attribute: a stable code plus its Hebrew label.</summary>
public sealed record AllowedValue(string Value, string LabelHe);

/// <summary>
/// Registry entry: the meaning, type and rules of ONE semantic attribute, identified by a globally
/// unique key and reusable across categories (via <see cref="CategoryAttribute"/>).
/// Different concepts get different keys: <c>waterproof</c> and <c>water_resistant</c> are never merged.
/// The key and data type are immutable once created, because stored product values depend on them.
/// </summary>
public sealed class AttributeDefinition
{
    public const int LabelMaxLength = 100;
    public const int DescriptionMaxLength = 500;
    public const int UnitMaxLength = 20;
    public const int SynonymMaxLength = 60;
    public const int MaxAllowedValues = 100;

    /// <summary>Upper bound for a single text value.</summary>
    public const int TextValueMaxLength = 200;

    public long Id { get; private set; }
    public string Key { get; private set; } = string.Empty;
    public string LabelHe { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public AttributeDataType DataType { get; private set; }

    /// <summary>Required for enum / enum_list, NULL for every other type.</summary>
    public IReadOnlyList<AllowedValue>? AllowedValues { get; private set; }

    /// <summary>Agreed unit for numeric values (closed list: <see cref="AttributeUnits"/>). Values are plain numbers in that unit.</summary>
    public string? Unit { get; private set; }

    /// <summary>Hebrew phrasings of the same concept. Synonyms never widen the meaning.</summary>
    public IReadOnlyList<string> Synonyms { get; private set; } = [];

    public bool IsFilterable { get; private set; }
    public bool IsSearchable { get; private set; }
    public bool IsActive { get; private set; }

    private AttributeDefinition() { } // EF Core

    public AttributeDefinition(string key, string labelHe, string description, AttributeDataType dataType,
        IEnumerable<AllowedValue>? allowedValues, string? unit, IEnumerable<string>? synonyms,
        bool isFilterable, bool isSearchable)
    {
        Key = CatalogFormats.Code(key, "Attribute key");
        DataType = dataType;

        var trimmedUnit = CatalogFormats.OptionalText(unit, "Unit", UnitMaxLength);
        if (trimmedUnit is not null && !dataType.IsNumeric())
            throw new DomainRuleException("invalid_unit", "Only integer/decimal attributes can have a unit.");
        if (trimmedUnit is not null && !AttributeUnits.IsSupported(trimmedUnit))
            throw new DomainRuleException("unsupported_unit",
                $"Unknown unit '{trimmedUnit}'. Supported: {string.Join(", ", AttributeUnits.All)}.");
        Unit = trimmedUnit;

        if (dataType.IsEnumeration()) SetAllowedValues(allowedValues ?? []);
        else if (allowedValues is not null)
            throw new DomainRuleException("invalid_allowed_values", "Only enum/enum_list attributes can declare allowed values.");

        UpdateMetadata(labelHe, description, synonyms, isFilterable, isSearchable);
        IsActive = true;
    }

    public void UpdateMetadata(string labelHe, string description, IEnumerable<string>? synonyms, bool isFilterable, bool isSearchable)
    {
        LabelHe = CatalogFormats.RequiredText(labelHe, "Attribute label", LabelMaxLength);
        Description = CatalogFormats.RequiredText(description, "Attribute description", DescriptionMaxLength);
        Synonyms = (synonyms ?? [])
            .Select(s => CatalogFormats.RequiredText(s, "Synonym", SynonymMaxLength))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        IsFilterable = isFilterable;
        IsSearchable = isSearchable;
    }

    /// <summary>
    /// Replaces the allowed values. The caller must verify that no stored product value becomes
    /// invalid (see Application.AttributeRegistryService), since that needs product data.
    /// </summary>
    public void SetAllowedValues(IEnumerable<AllowedValue> values)
    {
        if (!DataType.IsEnumeration())
            throw new DomainRuleException("invalid_allowed_values", "Only enum/enum_list attributes have allowed values.");

        var normalized = values
            .Select(v => new AllowedValue(
                CatalogFormats.Code(v.Value, "Allowed value"),
                CatalogFormats.RequiredText(v.LabelHe, "Allowed value label", LabelMaxLength)))
            .ToArray();
        if (normalized.Length is 0 or > MaxAllowedValues)
            throw new DomainRuleException("invalid_allowed_values", $"Enum attributes need 1..{MaxAllowedValues} allowed values.");
        if (normalized.Select(v => v.Value).Distinct(StringComparer.Ordinal).Count() != normalized.Length)
            throw new DomainRuleException("invalid_allowed_values", "Allowed values must be unique.");
        AllowedValues = normalized;
    }

    /// <summary>The caller must first verify the attribute is neither assigned to a category nor used by a product.</summary>
    public void Deactivate() => IsActive = false;

    public bool IsAllowedValue(string code) => AllowedValues?.Any(v => v.Value == code) == true;

    public string LabelFor(string code) => AllowedValues?.FirstOrDefault(v => v.Value == code)?.LabelHe ?? code;
}
