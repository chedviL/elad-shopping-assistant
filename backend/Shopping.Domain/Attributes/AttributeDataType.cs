using Shopping.Domain.Common;

namespace Shopping.Domain.Attributes;

/// <summary>The small, explicit set of supported attribute types. No recursive/object types.</summary>
public enum AttributeDataType
{
    Boolean,
    Integer,
    Decimal,
    Text,
    Enum,
    EnumList,
}

public static class AttributeDataTypes
{
    private static readonly Dictionary<AttributeDataType, string> Codes = new()
    {
        [AttributeDataType.Boolean] = "boolean",
        [AttributeDataType.Integer] = "integer",
        [AttributeDataType.Decimal] = "decimal",
        [AttributeDataType.Text] = "text",
        [AttributeDataType.Enum] = "enum",
        [AttributeDataType.EnumList] = "enum_list",
    };

    /// <summary>Stable codes stored in the database and used in contracts.</summary>
    public static IReadOnlyCollection<string> AllCodes => Codes.Values;

    public static string ToCode(this AttributeDataType type) => Codes[type];

    public static AttributeDataType Parse(string? code) =>
        Codes.FirstOrDefault(kv => kv.Value == code?.Trim()) is { Value: not null } match
            ? match.Key
            : throw new DomainRuleException("invalid_data_type", $"Unknown attribute data type '{code}'. Supported: {string.Join(", ", Codes.Values)}.");

    public static bool IsEnumeration(this AttributeDataType type) => type is AttributeDataType.Enum or AttributeDataType.EnumList;

    public static bool IsNumeric(this AttributeDataType type) => type is AttributeDataType.Integer or AttributeDataType.Decimal;
}
