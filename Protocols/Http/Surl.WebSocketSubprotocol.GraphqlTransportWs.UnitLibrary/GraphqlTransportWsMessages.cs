using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// The messages the server sends, in the JSON <c>PROTOCOL.md</c> gives them.
/// </summary>
internal static class GraphqlTransportWsMessages
{
    /// <summary>The <c>connection_ack</c> a <c>connection_init</c> is answered with, with no payload.</summary>
    public static string ConnectionAck() => Write(writer => writer.WriteString("type", "connection_ack"));

    /// <summary>The <c>pong</c> a <c>ping</c> is answered with, with no payload.</summary>
    public static string Pong() => Write(writer => writer.WriteString("type", "pong"));

    /// <summary>A <c>complete</c> for an operation.</summary>
    /// <param name="id">The operation's id.</param>
    public static string Complete(string id) => Write(writer =>
    {
        writer.WriteString("id", id);
        writer.WriteString("type", "complete");
    });

    /// <summary>A <c>next</c> carrying one result.</summary>
    /// <param name="id">The operation's id.</param>
    /// <param name="resultJson">The result: a JSON object, sent verbatim.</param>
    public static string Next(string id, string resultJson) => Write(writer =>
    {
        writer.WriteString("id", id);
        writer.WriteString("type", "next");
        writer.WritePropertyName("payload");
        writer.WriteRawValue(resultJson);
    });

    /// <summary>An <c>error</c> carrying one GraphQL error.</summary>
    /// <param name="id">The operation's id.</param>
    /// <param name="message">The GraphQL error's message.</param>
    public static string Error(string id, string message) => Write(writer =>
    {
        writer.WriteString("id", id);
        writer.WriteString("type", "error");
        writer.WriteStartArray("payload");
        writer.WriteStartObject();
        writer.WriteString("message", message);
        writer.WriteEndObject();
        writer.WriteEndArray();
    });

    private static string Write(Action<Utf8JsonWriter> members)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            members(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
