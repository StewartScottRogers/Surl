using System.Globalization;
using System.Text;
using Surl.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// Turns bus messages into <c>MESSAGE</c> frames and <c>SEND</c> frames into bus messages, as the <c>stomp://</c> server does, so a
/// message published here reads the same through it.
/// </summary>
internal static class StompMessageFrames
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // STOMP's own headers on SEND: never passed on to the bus as string headers.
    private static readonly HashSet<string> SendHeaders = new(StringComparer.Ordinal)
    {
        "destination", "content-length", "content-type", "receipt", "transaction",
    };

    // STOMP's own headers on MESSAGE: a bus header so named is never written.
    private static readonly HashSet<string> MessageHeaders = new(StringComparer.Ordinal)
    {
        "destination", "message-id", "subscription", "ack", "content-type", "content-length", "receipt", "transaction",
    };

    /// <summary>
    /// The bus message a <c>SEND</c> publishes: at quality of service 1, the body exact, its <c>content-type</c> as the content type
    /// and every other header but STOMP's own as a string header, names and order kept ("SEND": user-defined headers pass through).
    /// </summary>
    /// <param name="topic">The canonical topic.</param>
    /// <param name="send">The <c>SEND</c> frame.</param>
    public static BusMessage ToBusMessage(string topic, StompFrame send) => new(topic, send.Body)
    {
        QualityOfService = BusQualityOfService.AtLeastOnce,
        ContentType = send.Header("content-type"),
        Headers = [.. send.Headers.Where(header => !SendHeaders.Contains(header.Key)).Select(header => new BusMessageHeader(header.Key, header.Value))],
    };

    /// <summary>
    /// The <c>MESSAGE</c> frame for <paramref name="message"/> ("MESSAGE"): <c>destination</c>, <c>message-id</c>,
    /// <c>subscription</c>, <c>ack</c> under a client mode, <c>content-type</c> when known, <c>content-length</c>, then the bus
    /// headers that are not STOMP's own and hold no U+0000, and the body exact.
    /// </summary>
    /// <param name="destination">The STOMP destination, <c>/topic/&lt;t&gt;</c> or <c>/queue/&lt;q&gt;</c>.</param>
    /// <param name="messageId">The message id.</param>
    /// <param name="subscription">The subscription it is delivered to.</param>
    /// <param name="message">The bus message.</param>
    /// <returns>The frame, or <see langword="null"/> when the body is not UTF-8, which a text message cannot carry.</returns>
    public static StompFrame? ToMessageFrame(string destination, string messageId, StompSubscription subscription, BusMessage message)
    {
        if (!IsUtf8(message.Payload))
        {
            return null;
        }

        var headers = new List<KeyValuePair<string, string>>
        {
            new("destination", destination),
            new("message-id", messageId),
            new("subscription", subscription.Id),
        };
        if (subscription.RequiresAcknowledgement)
        {
            headers.Add(new("ack", messageId));
        }

        if (message.ContentType is { } contentType)
        {
            headers.Add(new("content-type", contentType));
        }

        headers.Add(new("content-length", message.Payload.Length.ToString(CultureInfo.InvariantCulture)));
        headers.AddRange(message.Headers.Where(IsWritable).Select(header => new KeyValuePair<string, string>(header.Name, header.Value)));

        return new StompFrame("MESSAGE", headers, message.Payload);
    }

    private static bool IsUtf8(ReadOnlyMemory<byte> payload)
    {
        try
        {
            _ = StrictUtf8.GetCharCount(payload.Span);

            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static bool IsWritable(BusMessageHeader header) =>
        !MessageHeaders.Contains(header.Name)
        && !header.Name.Contains('\0', StringComparison.Ordinal)
        && !header.Value.Contains('\0', StringComparison.Ordinal);
}
