using System.Buffers;
using System.Text;
using System.Text.Json;
using Surl.Otlp;

namespace Surl.Composition.Stores;

/// <summary>Shows the nested parts of a stored OTLP record (span events and links, metric data points) as JSON text for a read.</summary>
internal static class OtlpRecordJson
{
    public static string SpanEvents(IReadOnlyList<OtlpSpanEvent> events) =>
        WriteArray(events, (writer, item) =>
        {
            writer.WriteString("name", item.Name);
            writer.WriteString("timeUnixNano", item.TimeUnixNano);
            writer.WritePropertyName("attributes");
            writer.WriteRawValue(OtlpAttributeJson.Of(item.Attributes));
            writer.WriteNumber("droppedAttributesCount", item.DroppedAttributesCount);
        });

    public static string SpanLinks(IReadOnlyList<OtlpSpanLink> links) =>
        WriteArray(links, (writer, item) =>
        {
            writer.WriteString("traceId", item.TraceId);
            writer.WriteString("spanId", item.SpanId);
            writer.WriteString("traceState", item.TraceState);
            writer.WritePropertyName("attributes");
            writer.WriteRawValue(OtlpAttributeJson.Of(item.Attributes));
        });

    public static string DataPoints(IReadOnlyList<OtlpDataPoint> points) =>
        WriteArray(points, (writer, item) =>
        {
            writer.WritePropertyName("attributes");
            writer.WriteRawValue(OtlpAttributeJson.Of(item.Attributes));
            writer.WriteString("startTimeUnixNano", item.StartTimeUnixNano);
            writer.WriteString("timeUnixNano", item.TimeUnixNano);
            writer.WriteString("valueType", item.ValueType);
            writer.WriteString("value", item.Value);
            writer.WriteString("count", item.Count);
            writer.WriteString("sum", item.Sum);
            writer.WriteString("minimum", item.Minimum);
            writer.WriteString("maximum", item.Maximum);
            WriteStrings(writer, "bucketCounts", item.BucketCounts);
            WriteStrings(writer, "explicitBounds", item.ExplicitBounds);
        });

    private static void WriteStrings(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    private static string WriteArray<T>(IReadOnlyList<T> items, Action<Utf8JsonWriter, T> writeMembers)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var item in items)
            {
                writer.WriteStartObject();
                writeMembers(writer, item);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
