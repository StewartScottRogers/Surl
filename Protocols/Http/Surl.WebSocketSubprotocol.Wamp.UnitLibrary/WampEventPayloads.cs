using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Surl.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// How a WAMP publication is held on the shared message bus and how a bus message becomes an <c>EVENT</c>'s payload (ADR-0225
/// decision 4: "arguments as a JSON array payload").
/// </summary>
/// <remarks>
/// A <c>PUBLISH</c>'s <c>Arguments</c> list is the bus payload, as the client wrote it. Its <c>ArgumentsKw</c> dictionary and the
/// publication id the broker chose are two headers, so every WAMP subscriber sees one publication with one id and its keyword
/// arguments. A message another protocol published reaches a WAMP subscriber as one argument: the payload as it is when it is a
/// JSON array, else its text as one string, else, for bytes that are not UTF-8, WAMP's binary convention (a string of
/// <c>\u0000</c> and Base64).
/// </remarks>
internal static class WampEventPayloads
{
    /// <summary>The header that carries the publication id.</summary>
    public const string PublicationHeader = "wamp-publication";

    /// <summary>The header that carries the <c>ArgumentsKw</c> dictionary as JSON text.</summary>
    public const string ArgumentsKwHeader = "wamp-arguments-kw";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// The bus message a <c>PUBLISH</c> becomes.
    /// </summary>
    /// <param name="topic">The canonical topic.</param>
    /// <param name="publish">The <c>PUBLISH</c>.</param>
    /// <param name="publication">The publication id the broker chose.</param>
    public static BusMessage ToBusMessage(string topic, WampPublish publish, long publication)
    {
        List<BusMessageHeader> headers = [new(PublicationHeader, publication.ToString(CultureInfo.InvariantCulture))];
        if (publish.ArgumentsKwJson is { } keywordArguments)
        {
            headers.Add(new BusMessageHeader(ArgumentsKwHeader, keywordArguments));
        }

        var hasArguments = publish.ArgumentsJson is not null;

        return new BusMessage(topic, hasArguments ? Encoding.UTF8.GetBytes(publish.ArgumentsJson!) : ReadOnlyMemory<byte>.Empty)
        {
            Headers = headers,
            Utf8Payload = hasArguments,
            ContentType = hasArguments ? "application/json" : null,
        };
    }

    /// <summary>
    /// The <c>Arguments</c> list an <c>EVENT</c> carries for <paramref name="message"/>.
    /// </summary>
    /// <param name="message">A bus message.</param>
    /// <returns>The list as JSON text, or <see langword="null"/> when the message has no payload.</returns>
    public static string? ArgumentsOf(BusMessage message)
    {
        if (message.Payload.IsEmpty)
        {
            return null;
        }

        string text;
        try
        {
            text = StrictUtf8.GetString(message.Payload.Span);
        }
        catch (DecoderFallbackException)
        {
            return OneArgument("\0" + Convert.ToBase64String(message.Payload.Span));
        }

        return TryReadJsonArray(text) ?? OneArgument(text);
    }

    /// <summary>
    /// The <c>ArgumentsKw</c> dictionary an <c>EVENT</c> carries for <paramref name="message"/>.
    /// </summary>
    /// <param name="message">A bus message.</param>
    /// <returns>The dictionary as JSON text, or <see langword="null"/> when the message carries none or what it carries is not a JSON object.</returns>
    public static string? ArgumentsKwOf(BusMessage message)
    {
        var header = message.Headers.FirstOrDefault(candidate => candidate.Name == ArgumentsKwHeader);

        return header is not null && IsJsonObject(header.Value) ? header.Value : null;
    }

    /// <summary>
    /// The publication id a WAMP publisher's message carries.
    /// </summary>
    /// <param name="message">A bus message.</param>
    /// <returns>The id, or <see langword="null"/> for a message another protocol published.</returns>
    public static long? PublicationOf(BusMessage message)
    {
        var header = message.Headers.FirstOrDefault(candidate => candidate.Name == PublicationHeader);

        return header is not null && long.TryParse(header.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var publication) ? publication : null;
    }

    private static string? TryReadJsonArray(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);

            return document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.GetRawText() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsJsonObject(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);

            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string OneArgument(string text)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            writer.WriteStringValue(text);
            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
