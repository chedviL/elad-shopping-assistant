using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Shopping.Application.Search.Structured;

/// <summary>
/// Writes <see cref="TypedValue"/> as <c>{"kind": ..., "value": ...}</c>: decimals as invariant strings (no float
/// rounding on the wire), integers and booleans as JSON natives, sizes as <c>{system, label}</c>, none as null.
/// Typed values are produced by .NET only, so reading them back is not supported.
/// </summary>
public sealed class TypedValueJsonConverter : JsonConverter<TypedValue>
{
    public override TypedValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new JsonException("TypedValue is output-only.");

    public override void Write(Utf8JsonWriter writer, TypedValue value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", value.Kind);
        writer.WritePropertyName("value");
        switch (value.Value)
        {
            case null: writer.WriteNullValue(); break;
            case string s: writer.WriteStringValue(s); break;
            case bool b: writer.WriteBooleanValue(b); break;
            case long l: writer.WriteNumberValue(l); break;
            case decimal d: writer.WriteStringValue(d.ToString(CultureInfo.InvariantCulture)); break;
            case SizeKey size: WriteSize(writer, size); break;
            case IReadOnlyList<SizeKey> sizes:
                writer.WriteStartArray();
                foreach (var size in sizes) WriteSize(writer, size);
                writer.WriteEndArray();
                break;
            case IReadOnlyList<string> codes:
                writer.WriteStartArray();
                foreach (var code in codes) writer.WriteStringValue(code);
                writer.WriteEndArray();
                break;
            default: throw new JsonException($"Unsupported TypedValue payload {value.Value.GetType().Name}.");
        }
        writer.WriteEndObject();
    }

    private static void WriteSize(Utf8JsonWriter writer, SizeKey size)
    {
        writer.WriteStartObject();
        writer.WriteString("system", size.System);
        writer.WriteString("label", size.Label);
        writer.WriteEndObject();
    }
}
