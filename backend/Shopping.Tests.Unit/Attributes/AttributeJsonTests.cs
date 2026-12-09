using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;
using Shopping.Domain.Common;

namespace Shopping.Tests.Unit.Attributes;

public sealed class AttributeJsonTests
{
    [Theory]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("not json")]
    public void Only_a_json_object_is_accepted(string json) =>
        Assert.Equal("attributes_not_object", Assert.Throws<DomainRuleException>(() => AttributeJson.Parse(json)).Code);

    [Fact]
    public void Explicit_null_is_rejected_because_unknown_means_omitting_the_key() =>
        Assert.Equal("null_attribute_value", Assert.Throws<DomainRuleException>(() => AttributeJson.Parse("""{"waterproof": null}""")).Code);

    [Theory]
    [InlineData("""{"a": {"b": 1}}""")]
    [InlineData("""{"a": [1, 2]}""")]
    [InlineData("""{"a": 1e400}""")]
    public void Nested_or_unsupported_values_are_rejected(string json) =>
        Assert.Equal("invalid_attribute_value", Assert.Throws<DomainRuleException>(() => AttributeJson.Parse(json)).Code);

    [Fact]
    public void Duplicate_keys_are_rejected() =>
        Assert.Equal("duplicate_attribute_key", Assert.Throws<DomainRuleException>(() => AttributeJson.Parse("""{"a": true, "a": false}""")).Code);

    [Fact]
    public void Round_trip_is_canonical_and_lossless()
    {
        var parsed = AttributeJson.Parse("""{"z": ["b","a"], "waterproof": false, "liters": 22.50, "material": "nylon"}""");
        var json = AttributeJson.Serialize(parsed);
        Assert.Equal("""{"liters":22.5,"material":"nylon","waterproof":false,"z":["b","a"]}""", json); // ordinal key order
        Assert.Equal(parsed, AttributeJson.Parse(json));
        Assert.False(parsed.Get("waterproof")!.Boolean);
        Assert.Equal(AttributeValueKind.Boolean, parsed.Get("waterproof")!.Kind);
    }
}
