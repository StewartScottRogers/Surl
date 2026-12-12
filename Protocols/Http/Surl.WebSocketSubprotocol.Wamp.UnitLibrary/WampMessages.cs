using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// The messages the broker sends, as the JSON arrays WAMP's "Messages" give them.
/// </summary>
internal static class WampMessages
{
    /// <summary><c>[WELCOME, Session|id, {"roles": {"broker": {}}}]</c>: the Basic Profile broker.</summary>
    /// <param name="session">The session id.</param>
    public static string Welcome(long session) => Write(writer =>
    {
        writer.WriteNumberValue(WampMessageTypes.Welcome);
        writer.WriteNumberValue(session);
        writer.WriteStartObject();
        writer.WriteStartObject("roles");
        writer.WriteStartObject("broker");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    });

    /// <summary><c>[ABORT, {"message": ...}, Reason|uri]</c>.</summary>
    /// <param name="reason">The reason URI.</param>
    /// <param name="message">A human-readable explanation.</param>
    public static string Abort(string reason, string message) => Write(writer =>
    {
        writer.WriteNumberValue(WampMessageTypes.Abort);
        writer.WriteStartObject();
        writer.WriteString("message", message);
        writer.WriteEndObject();
        writer.WriteStringValue(reason);
    });

    /// <summary><c>[GOODBYE, {}, Reason|uri]</c>.</summary>
    /// <param name="reason">The reason URI.</param>
    public static string Goodbye(string reason) => Write(writer =>
    {
        writer.WriteNumberValue(WampMessageTypes.Goodbye);
        writer.WriteStartObject();
        writer.WriteEndObject();
        writer.WriteStringValue(reason);
    });

    /// <summary><c>[SUBSCRIBED, SUBSCRIBE.Request|id, Subscription|id]</c>.</summary>
    /// <param name="request">The request id.</param>
    /// <param name="subscription">The subscription id.</param>
    public static string Subscribed(long request, long subscription) => Ids(WampMessageTypes.Subscribed, request, subscription);

    /// <summary><c>[UNSUBSCRIBED, UNSUBSCRIBE.Request|id]</c>.</summary>
    /// <param name="request">The request id.</param>
    public static string Unsubscribed(long request) => Ids(WampMessageTypes.Unsubscribed, request);

    /// <summary><c>[PUBLISHED, PUBLISH.Request|id, Publication|id]</c>.</summary>
    /// <param name="request">The request id.</param>
    /// <param name="publication">The publication id.</param>
    public static string Published(long request, long publication) => Ids(WampMessageTypes.Published, request, publication);

    /// <summary><c>[ERROR, REQUEST.Type, REQUEST.Request|id, {}, Error|uri]</c>.</summary>
    /// <param name="requestType">The type code of the request that failed.</param>
    /// <param name="request">The request id.</param>
    /// <param name="error">The error URI.</param>
    public static string Error(int requestType, long request, string error) => Write(writer =>
    {
        writer.WriteNumberValue(WampMessageTypes.Error);
        writer.WriteNumberValue(requestType);
        writer.WriteNumberValue(request);
        writer.WriteStartObject();
        writer.WriteEndObject();
        writer.WriteStringValue(error);
    });

    /// <summary><c>[EVENT, Subscription|id, Publication|id, {}, Arguments|list, ArgumentsKw|dict]</c>, the last two only when given.</summary>
    /// <param name="subscription">The subscription id.</param>
    /// <param name="publication">The publication id.</param>
    /// <param name="argumentsJson">The <c>Arguments</c> list as JSON text, or <see langword="null"/>.</param>
    /// <param name="argumentsKwJson">The <c>ArgumentsKw</c> dictionary as JSON text, or <see langword="null"/>.</param>
    public static string Event(long subscription, long publication, string? argumentsJson, string? argumentsKwJson) => Write(writer =>
    {
        writer.WriteNumberValue(WampMessageTypes.Event);
        writer.WriteNumberValue(subscription);
        writer.WriteNumberValue(publication);
        writer.WriteStartObject();
        writer.WriteEndObject();
        if (argumentsJson is null && argumentsKwJson is null)
        {
            return;
        }

        writer.WriteRawValue(argumentsJson ?? "[]");
        if (argumentsKwJson is not null)
        {
            writer.WriteRawValue(argumentsKwJson);
        }
    });

    private static string Ids(int typeCode, params long[] ids) => Write(writer =>
    {
        writer.WriteNumberValue(typeCode);
        foreach (var id in ids)
        {
            writer.WriteNumberValue(id);
        }
    });

    private static string Write(Action<Utf8JsonWriter> elements)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            elements(writer);
            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
