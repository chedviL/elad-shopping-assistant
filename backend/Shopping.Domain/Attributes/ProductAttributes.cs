using System.Collections.Immutable;

namespace Shopping.Domain.Attributes;

/// <summary>
/// Immutable map of attribute key → value, stored as a JSONB object on the product.
/// A missing key means "unknown". Keys are kept in ordinal order so serialization and
/// hashing are deterministic.
/// </summary>
public sealed class ProductAttributes : IEquatable<ProductAttributes>
{
    public static readonly ProductAttributes Empty = new(ImmutableSortedDictionary.Create<string, AttributeValue>(StringComparer.Ordinal));

    private readonly ImmutableSortedDictionary<string, AttributeValue> _values;

    private ProductAttributes(ImmutableSortedDictionary<string, AttributeValue> values) => _values = values;

    public static ProductAttributes From(IEnumerable<KeyValuePair<string, AttributeValue>> values) =>
        new(values.ToImmutableSortedDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal));

    public int Count => _values.Count;

    public IEnumerable<string> Keys => _values.Keys;

    public IEnumerable<KeyValuePair<string, AttributeValue>> Entries => _values;

    public bool Contains(string key) => _values.ContainsKey(key);

    public AttributeValue? Get(string key) => _values.TryGetValue(key, out var v) ? v : null;

    public ProductAttributes With(string key, AttributeValue value) => new(_values.SetItem(key, value));

    public ProductAttributes Without(string key) => new(_values.Remove(key));

    public bool Equals(ProductAttributes? other) =>
        other is not null && _values.Count == other._values.Count
        && _values.All(kv => other._values.TryGetValue(kv.Key, out var v) && v.Equals(kv.Value));

    public override bool Equals(object? obj) => Equals(obj as ProductAttributes);

    public override int GetHashCode() => _values.Aggregate(0, (h, kv) => HashCode.Combine(h, kv.Key, kv.Value));
}
