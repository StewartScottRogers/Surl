using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Surl.Otlp;

/// <summary>Writes an <see cref="OtlpValue" /> as the OTLP JSON mapping's <c>AnyValue</c> (64-bit integers as strings, bytes as base64).</summary>
internal static class OtlpValueJson
{
    private static readonly Dictionary<string, Action<Utf8JsonWriter, OtlpValue>> Writers = new()
    {
        ["string"] = (writer, value) => writer.WriteString("stringValue", value.Text),
        ["bool"] = (writer, value) => writer.WriteBoolean("boolValue", value.Text == "true"),
        ["int"] = (writer, value) => writer.WriteString("intValue", value.Text),
        ["double"] = WriteDouble,
        ["bytes"] = (writer, value) => writer.WriteString("bytesValue", value.Text),
        ["array"] = WriteArray,
        ["kvlist"] = WriteKeyValueList,
    };

    public static string Of(OtlpValue value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            Write(writer, value);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void Write(Utf8JsonWriter writer, OtlpValue value)
    {
        writer.WriteStartObject();
        if (Writers.TryGetValue(value.Type, out var write))
        {
            write(writer, value);
        }

        writer.WriteEndObject();
    }

    private static void WriteDouble(Utf8JsonWriter writer, OtlpValue value)
    {
        if (double.IsFinite(double.Parse(value.Text, CultureInfo.InvariantCulture)))
        {
            writer.WritePropertyName("doubleValue");
            writer.WriteRawValue(value.Text);
        }
        else
        {
            writer.WriteString("doubleValue", value.Text);
        }
    }

    private static void WriteArray(Utf8JsonWriter writer, OtlpValue value)
    {
        writer.WriteStartObject("arrayValue");
        writer.WriteStartArray("values");
        foreach (var item in value.Items)
        {
            Write(writer, item);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteKeyValueList(Utf8JsonWriter writer, OtlpValue value)
    {
        writer.WriteStartObject("kvlistValue");
        writer.WriteStartArray("values");
        foreach (var pair in value.Pairs)
        {
            writer.WriteStartObject();
            writer.WriteString("key", pair.Key);
            writer.WritePropertyName("value");
            Write(writer, pair.Value);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
