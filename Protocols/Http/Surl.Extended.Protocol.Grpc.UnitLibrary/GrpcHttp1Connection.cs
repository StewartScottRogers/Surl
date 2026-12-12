using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// One <c>grpc</c> or <c>grpcs</c> connection whose first bytes are an HTTP/1.1 request, not the HTTP/2
/// preface (ADR-0116 decision 13): gRPC-Web only, read with <c>Surl.HttpMessage</c>, one request after
/// another until the connection ends.
/// </summary>
/// <remarks>
/// A request that is not <c>POST</c> is <c>405</c> with <c>allow: POST</c>, and one whose <c>content-type</c>
/// is not gRPC-Web (<c>application/grpc</c> included) is <c>415</c>, each with <c>Connection: close</c>. The
/// body is read whole - <c>Content-Length</c> or chunked - before the call runs, bounded by <c>--max-filesize</c>
/// (a text body by its base64 length), and the response is chunked: each frame is one chunk, so a
/// server-streaming reply arrives as it is written. Keep-alive serves the next request until the client
/// sends <c>Connection: close</c>, the exchange ends, or an answer that leaves the connection unsure ends it.
/// </remarks>
/// <param name="handler">Serves each call.</param>
/// <param name="context">The exchange.</param>
/// <param name="connection">The connection; its first <paramref name="alreadyRead" /> bytes have been read.</param>
/// <param name="alreadyRead">The bytes read from the connection to tell HTTP/1.1 from the HTTP/2 preface.</param>
internal sealed class GrpcHttp1Connection(GrpcStreamHandler handler, ExchangeContext context, IConnection connection, ReadOnlyMemory<byte> alreadyRead)
{
    /// <summary>
    /// Serves the requests until the connection ends.
    /// </summary>
    /// <returns>
    /// <see langword="false" /> when the first head's request line is not one (or names a version past 1.x), so the
    /// bytes were neither HTTP/1.1 nor the preface and nothing was written; otherwise <see langword="true" />.
    /// </returns>
    public async Task<bool> ServeAsync()
    {
        var reader = new HttpConnectionReader(new AlreadyReadBytesConnection(connection, alreadyRead), context.Limits.MaxRequestHeadBytes);
        var isFirstHead = true;
        while (true)
        {
            var result = await reader.ReadNextRequestHeadAsync(context, isFirstHead);
            if (result.Outcome != HttpRequestHeadReadOutcome.HeadRead)
            {
                if (isFirstHead && result.Outcome is HttpRequestHeadReadOutcome.MalformedRequestLine or HttpRequestHeadReadOutcome.UnsupportedVersion)
                {
                    return false;
                }

                await RefuseHeadAsync(result.Outcome);
                return true;
            }

            if (!await ServeRequestAsync(reader, result.Head!))
            {
                return true;
            }

            isFirstHead = false;
        }
    }

    // True when the connection can serve another request.
    private async Task<bool> ServeRequestAsync(HttpConnectionReader reader, HttpRequestHead head)
    {
        var mediaType = (head.GetFieldValues("Content-Type").FirstOrDefault() ?? string.Empty).Split(';', 2)[0].Trim();
        var web = GrpcWebProfile.Read(mediaType, head.GetFieldValues("Accept").FirstOrDefault());
        var framing = HttpRequestBodyFraming.Of(head);
        var refusal = head.Method != "POST" ? HttpStatus.MethodNotAllowed
            : web is null ? UnsupportedMediaType
            : framing.Kind is HttpRequestBodyFramingKind.Unreadable or HttpRequestBodyFramingKind.InvalidContentLength ? HttpStatus.BadRequest
            : null;
        if (refusal is not null)
        {
            await RefuseAsync(refusal);
            return false;
        }

        var body = await ReadBodyAsync(reader, head, framing, web!);
        if (body.Outcome is GrpcHttp1RequestBodyOutcome.Malformed or GrpcHttp1RequestBodyOutcome.ClientLeft)
        {
            return false;
        }

        var stream = new Http1GrpcExchangeStream(connection, context, head, body.Bytes, body.Outcome is GrpcHttp1RequestBodyOutcome.PastTheLimit);
        await handler.ServeCallAsync(stream, mediaType, context.CancellationToken);

        return stream.IsResponseComplete && !stream.IsClosingAfterResponse && !context.CancellationToken.IsCancellationRequested;
    }

    // Answers 100 Continue when asked, reads the body, and answers 400 to chunked framing that is not RFC 9112's.
    private async Task<GrpcHttp1RequestBody> ReadBodyAsync(HttpConnectionReader reader, HttpRequestHead head, HttpRequestBodyFraming framing, GrpcWebProfile web)
    {
        if (framing.Kind is HttpRequestBodyFramingKind.ContentLength or HttpRequestBodyFramingKind.Chunked && ExpectsContinue(head))
        {
            await connection.WriteAsync(new HttpResponseHead(HttpStatus.Continue).ToBytes(), context.CancellationToken);
        }

        var body = await GrpcHttp1RequestBody.ReadAsync(reader, framing, BodyLimit(web), context.CancellationToken);
        if (body.Outcome is GrpcHttp1RequestBodyOutcome.Malformed)
        {
            await RefuseAsync(HttpStatus.BadRequest);
        }

        return body;
    }

    private static HttpStatus UnsupportedMediaType { get; } = new(415, "Unsupported Media Type");

    private static bool ExpectsContinue(HttpRequestHead head) =>
        head.GetFieldValues("Expect").Any(value => value.Trim().Equals("100-continue", StringComparison.OrdinalIgnoreCase));

    // The most bytes the body may hold: --max-filesize, or its base64 length for a text body (ADR-0116 decision 12).
    private int BodyLimit(GrpcWebProfile web)
    {
        var maximumCallLength = context.Limits.MaxUploadBytes is 0 ? long.MaxValue : context.Limits.MaxUploadBytes;
        var limit = web.IsRequestText ? GrpcWebTextDecoder.EncodedBound(maximumCallLength) : maximumCallLength;

        return (int)Math.Min(limit, Array.MaxLength - 1L);
    }

    private static HttpStatus? StatusForUnreadHead(HttpRequestHeadReadOutcome outcome) => outcome switch
    {
        HttpRequestHeadReadOutcome.HeadTooLarge => HttpStatus.RequestHeaderFieldsTooLarge,
        HttpRequestHeadReadOutcome.HeadTimedOut => HttpStatus.RequestTimeout,
        HttpRequestHeadReadOutcome.UnsupportedVersion => HttpStatus.HttpVersionNotSupported,
        HttpRequestHeadReadOutcome.MalformedRequestLine or HttpRequestHeadReadOutcome.MalformedHeaderField or HttpRequestHeadReadOutcome.WhitespaceBeforeColon => HttpStatus.BadRequest,
        _ => null,
    };

    // A connection that closed, or timed out before a byte, is answered with nothing.
    private async Task RefuseHeadAsync(HttpRequestHeadReadOutcome outcome)
    {
        if (StatusForUnreadHead(outcome) is { } status)
        {
            await RefuseAsync(status);
        }
    }

    private async Task RefuseAsync(HttpStatus status)
    {
        var head = new HttpResponseHead(status)
            .AddField("Allow", status == HttpStatus.MethodNotAllowed ? "POST" : null)
            .AddField("Content-Length", "0")
            .AddField("Connection", "close");
        await connection.WriteAsync(head.ToBytes(), context.CancellationToken);
    }
}
