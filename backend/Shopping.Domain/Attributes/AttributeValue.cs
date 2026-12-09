using System.Globalization;

namespace Shopping.Domain.Attributes;

public enum AttributeValueKind
{
    Boolean,
    Number,
    Text,
    TextList,
}

/// <summary>
/// One stored attribute value, limited to JSON-native scalar kinds (boolean, number, string,
/// list of strings). There is deliberately NO null kind and NO nested object kind:
/// "unknown" is represented by the key being absent, never by null, false, 0 or "".
/// The registry definition decides how a kind is interpreted (e.g. Number as integer vs decimal,
/// Text as free text vs enum code).
/// </summary>
public sealed class AttributeValue : IEquatable<AttributeValue>
{
    private AttributeValue(AttributeValueKind kind, bool boolean, decimal number, string? text, IReadOnlyList<string>? list)
    {
        Kind = kind;
        Boolean = boolean;
        Number = number;
        Text = text;
        TextList = list;
    }

    public AttributeValueKind Kind { get; }
    public bool Boolean { get; }
    public decimal Number { get; }
    public string? Text { get; }
    public IReadOnlyList<string>? TextList { get; }

    public static AttributeValue Of(bool value) => new(AttributeValueKind.Boolean, value, 0, null, null);

    /// <summary>Numbers are normalized (trailing zeros removed) so 20, 20.0 and 20.00 are the same value.</summary>
    public static AttributeValue Of(decimal value) => new(AttributeValueKind.Number, false, Normalize(value), null, null);

    public static AttributeValue Of(string value) => new(AttributeValueKind.Text, false, 0, value, null);

    public static AttributeValue Of(IEnumerable<string> values) => new(AttributeValueKind.TextList, false, 0, null, values.ToArray());

    /// <summary>Invariant, round-trippable rendering used for hashing and display.</summary>
    public override string ToString() => Kind switch
    {
        AttributeValueKind.Boolean => Boolean ? "true" : "false",
        AttributeValueKind.Number => Number.ToString(CultureInfo.InvariantCulture),
        AttributeValueKind.Text => Text!,
        _ => "[" + string.Join(",", TextList!) + "]",
    };

    public bool Equals(AttributeValue? other) =>
        other is not null && Kind == other.Kind && Kind switch
        {
            AttributeValueKind.Boolean => Boolean == other.Boolean,
            AttributeValueKind.Number => Number == other.Number,
            AttributeValueKind.Text => string.Equals(Text, other.Text, StringComparison.Ordinal),
            _ => TextList!.SequenceEqual(other.TextList!, StringComparer.Ordinal),
        };

    public override bool Equals(object? obj) => Equals(obj as AttributeValue);

    public override int GetHashCode() => HashCode.Combine(Kind, ToString());

    private static decimal Normalize(decimal value) => value / 1.0000000000000000000000000000m;
}
