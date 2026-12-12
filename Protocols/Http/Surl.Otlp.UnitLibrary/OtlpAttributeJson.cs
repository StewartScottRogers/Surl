using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Surl.Otlp;

/// <summary>
/// Shows attributes and attribute values as the OTLP JSON mapping writes them (ADR-0212 decision 5: "reads show a value as JSON of
/// its type"): a value is <c>{"stringValue":"x"}</c>, <c>{"intValue":"7"}</c> and so on, an attribute list is
/// <c>[{"key":"k","value":{...}}]</c>. The <c>otlp</c> store's reads use it.
/// </summary>
public static class OtlpAttributeJson
{
    /// <summary>One value as the <c>AnyValue</c> JSON object.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The JSON text.</returns>
    public static string OfValue(OtlpValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return OtlpValueJson.Of(value);
    }

    /// <summary>A list of attributes as a JSON array of <c>{"key":...,"value":...}</c> objects.</summary>
    /// <param name="attributes">The attributes, in the order sent.</param>
    /// <returns>The JSON text; <c>[]</c> for none.</returns>
    public static string Of(IReadOnlyList<OtlpAttribute> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var attribute in attributes)
            {
                writer.WriteStartObject();
                writer.WriteString("key", attribute.Key);
                writer.WritePropertyName("value");
                writer.WriteRawValue(OtlpValueJson.Of(attribute.Value));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
