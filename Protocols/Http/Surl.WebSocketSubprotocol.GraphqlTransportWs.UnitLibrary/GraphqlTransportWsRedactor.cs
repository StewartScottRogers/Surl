using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// Keeps a credential out of the exchange log and the event stream (ADR-0182): the payload of a <c>connection_init</c> is where a
/// client puts its token, so it is written as <c>"****"</c>.
/// </summary>
internal static class GraphqlTransportWsRedactor
{
    /// <summary>
    /// Redacts <paramref name="text"/>.
    /// </summary>
    /// <param name="text">A message's text.</param>
    /// <returns>The text with a <c>connection_init</c>'s payload hidden; any other text as it is.</returns>
    public static string Redact(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);

            return HoldsInitPayload(document.RootElement) ? RewriteWithoutPayload(document.RootElement) : text;
        }
        catch (JsonException)
        {
            return text;
        }
    }

    private static bool HoldsInitPayload(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("type", out var type)
        && type.ValueKind == JsonValueKind.String
        && type.GetString() == "connection_init"
        && root.TryGetProperty("payload", out var payload)
        && payload.ValueKind != JsonValueKind.Null;

    private static string RewriteWithoutPayload(JsonElement root)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var property in root.EnumerateObject())
            {
                if (property.NameEquals("payload"))
                {
                    writer.WriteString(property.Name, "****");
                }
                else
                {
                    property.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
