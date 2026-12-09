using System.Text;
using System.Text.Json;
using Shopping.Domain.Attributes;
using Shopping.Domain.Common;

namespace Shopping.Application.Catalog;

/// <summary>
/// The JSON form of product attributes (the JSONB column and the import format).
/// Accepts only a JSON object whose values are booleans, numbers, strings or arrays of strings.
/// Rejects explicit null (unknown must be expressed by omitting the key), nested objects,
/// duplicate keys and non-object documents.
/// </summary>
public static class AttributeJson
{
    public static ProductAttributes Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Parse(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new DomainRuleException("attributes_not_object", $"Attributes are not valid JSON: {ex.Message}");
        }
    }

    public static ProductAttributes Parse(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Undefined) return ProductAttributes.Empty;
        if (element.ValueKind != JsonValueKind.Object)
            throw new DomainRuleException("attributes_not_object", "Attributes must be a JSON object.");

        var values = new Dictionary<string, AttributeValue>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (values.ContainsKey(property.Name))
                throw new DomainRuleException("duplicate_attribute_key", $"Attribute '{property.Name}' appears twice.");
            values[property.Name] = ParseValue(property.Name, property.Value);
        }
        return ProductAttributes.From(values);
    }

    public static string Serialize(ProductAttributes attributes)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in attributes.Entries) // ordinal key order → deterministic
            {
                writer.WritePropertyName(key);
                switch (value.Kind)
                {
                    case AttributeValueKind.Boolean: writer.WriteBooleanValue(value.Boolean); break;
                    case AttributeValueKind.Number: writer.WriteNumberValue(value.Number); break;
                    case AttributeValueKind.Text: writer.WriteStringValue(value.Text); break;
                    default:
                        writer.WriteStartArray();
                        foreach (var item in value.TextList!) writer.WriteStringValue(item);
                        writer.WriteEndArray();
                        break;
                }
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static AttributeValue ParseValue(string key, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.True: return AttributeValue.Of(true);
            case JsonValueKind.False: return AttributeValue.Of(false);
            case JsonValueKind.String: return AttributeValue.Of(value.GetString()!);
            case JsonValueKind.Number:
                return value.TryGetDecimal(out var number)
                    ? AttributeValue.Of(number)
                    : throw new DomainRuleException("invalid_attribute_value", $"{key}: number is out of range.");
            case JsonValueKind.Array:
                var items = new List<string>();
                foreach (var item in value.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                        throw new DomainRuleException("invalid_attribute_value", $"{key}: lists may only contain strings.");
                    items.Add(item.GetString()!);
                }
                return AttributeValue.Of(items);
            case JsonValueKind.Null:
                throw new DomainRuleException("null_attribute_value",
                    $"{key}: null is not a value. Omit the key when the value is unknown.");
            default:
                throw new DomainRuleException("invalid_attribute_value", $"{key}: nested objects are not supported.");
        }
    }
}
