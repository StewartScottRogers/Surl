using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// Keeps a credential out of the exchange log and the event stream (ADR-0182). The Basic Profile has no credential message; the
/// Advanced Profile's <c>[AUTHENTICATE, Signature|string, Extra|dict]</c> does, and a client may send one although this broker
/// answers it <c>ABORT</c>, so its signature (a ticket, or a challenge response) is written as <c>"****"</c>.
/// </summary>
internal static class WampRedactor
{
    /// <summary>
    /// Redacts <paramref name="text"/>.
    /// </summary>
    /// <param name="text">A message's text.</param>
    /// <returns>The text with an <c>AUTHENTICATE</c>'s signature hidden; any other text as it is.</returns>
    public static string Redact(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);

            return IsAuthenticate(document.RootElement) ? RewriteWithoutSignature(document.RootElement) : text;
        }
        catch (JsonException)
        {
            return text;
        }
    }

    private static bool IsAuthenticate(JsonElement root) =>
        root.ValueKind == JsonValueKind.Array
        && root.GetArrayLength() > 1
        && root[0].ValueKind == JsonValueKind.Number
        && root[0].TryGetInt32(out var typeCode)
        && typeCode == WampMessageTypes.Authenticate;

    private static string RewriteWithoutSignature(JsonElement root)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            var index = 0;
            foreach (var element in root.EnumerateArray())
            {
                if (index++ == 1)
                {
                    writer.WriteStringValue("****");
                }
                else
                {
                    element.WriteTo(writer);
                }
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
