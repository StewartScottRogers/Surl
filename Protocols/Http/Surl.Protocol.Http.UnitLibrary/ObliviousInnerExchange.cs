using System.Security.Cryptography;
using Surl.Http3;
using Surl.HttpServing;
using Surl.ObliviousHttp;

namespace Surl.Protocol.Http;

/// <summary>The request sealed inside an encapsulated request and the answer sealed back, mapped to and from the HTTP server's own types (ADR-0215 decision 3).</summary>
internal static class ObliviousInnerExchange
{
    // Fields a connection owns (RFC 9110 section 7.6.1, RFC 9113 section 8.2.2): they mean nothing to a client of a sealed answer.
    private static readonly string[] ConnectionFields = ["connection", "keep-alive", "proxy-connection", "transfer-encoding", "upgrade", "te"];

    /// <summary>What a gateway answers when the inner answer cannot be carried (RFC 9458 section 5.2: an encapsulated 502).</summary>
    public static BinaryHttpResponse BadGateway { get; } = ErrorResponse(502, "bad gateway");

    /// <summary>What a gateway answers when the opened request holds Binary HTTP that does not decode (RFC 9458 section 5.2: an encapsulated 400).</summary>
    public static BinaryHttpResponse MalformedRequest { get; } = ErrorResponse(400, "bad request");

    /// <summary>What a gateway answers when the opened request holds Binary HTTP past the limits (an encapsulated 413).</summary>
    public static BinaryHttpResponse RequestTooLarge { get; } = ErrorResponse(413, "content too large");

    /// <summary>What a gateway answers to an inner <c>Expect: 100-continue</c>, which RFC 9458 section 5.1 says it must refuse.</summary>
    public static BinaryHttpResponse ExpectationFailed { get; } = ErrorResponse(417, "expectation failed");

    /// <summary>The request the gateway's own answerer is asked; its body is held in memory.</summary>
    public static HttpRequest RequestOf(BinaryHttpRequest request, Http3RequestStream? stream = null) => new(
        request.Method,
        request.Path,
        request.Authority.Length == 0 ? null : request.Authority,
        [.. request.Fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))],
        new BufferedRequestBody(request.Content, stream));

    /// <summary>Whether the inner request asks for <c>100-continue</c>.</summary>
    public static bool ExpectsContinue(BinaryHttpRequest request) =>
        request.Fields.Any(field => field.Name == "expect" && string.Equals(field.Value.Trim(), "100-continue", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The Binary HTTP response for an inner answer, or <see langword="null"/> when it cannot be carried: a status outside 200 to 599, or a body past
    /// <paramref name="limit"/> bytes (an event stream that does not end included).
    /// </summary>
    public static async Task<BinaryHttpResponse?> ResponseOfAsync(HttpAnswer answer, int limit, CancellationToken cancellationToken)
    {
        if (answer.Status.Code is < 200 or > 599)
        {
            return null;
        }

        var content = await ReadBodyAsync(answer.Body, limit, cancellationToken);
        content = content is null ? null : CutAsAFaultRuleAsks(answer.BodyCut, content);

        return content is null
            ? null
            : new BinaryHttpResponse(
                [],
                answer.Status.Code,
                [.. answer.Fields.Where(field => !ConnectionFields.Contains(field.Key, StringComparer.OrdinalIgnoreCase)).Select(field => new BinaryHttpField(field.Key.ToLowerInvariant(), field.Value))],
                content,
                []);
    }

    // A sealed response is one message, so a fault rule's cut of it (ADR-0141 amendment 6) is a response carrying only
    // the body bytes before the cut, its content-length left as it was.
    private static byte[] CutAsAFaultRuleAsks(HttpAnswerBodyCut? cut, byte[] content)
    {
        if (cut is null || content.Length <= cut.AfterBytes)
        {
            return content;
        }

        cut.Publish();

        return content[..(int)cut.AfterBytes];
    }

    private static BinaryHttpResponse ErrorResponse(int status, string text) => new(
        [], status, [new("content-type", "text/plain; charset=utf-8")], System.Text.Encoding.ASCII.GetBytes(text), []);

    private static async Task<byte[]?> ReadBodyAsync(HttpAnswerBody body, int limit, CancellationToken cancellationToken)
    {
        using var captured = new CappedCaptureStream(limit);
        switch (body)
        {
            case HttpAnswerBody.Bytes bytes:
                await captured.WriteAsync(bytes.Content, cancellationToken);
                break;
            case HttpAnswerBody.ContentFile file when file.Range.ByteCount <= limit:
                await file.Store.CopyFileBytesAsync(file.Mapping, file.Range, captured, cancellationToken);
                break;
            case HttpAnswerBody.ContentFile:
                return null;
            case HttpAnswerBody.ContentFileParts parts when parts.Length <= limit:
                await parts.CopyToAsync(captured, cancellationToken);
                break;
            case HttpAnswerBody.ContentFileParts:
                return null;
            case HttpAnswerBody.Streamed streamed:
                await ReadStreamedAsync(streamed, captured, cancellationToken);
                break;
        }

        return captured.IsTruncated ? null : captured.Content();
    }

    // The producer is cut off as soon as it has written past the limit, so a body that never ends costs no more than the limit.
    private static async Task ReadStreamedAsync(HttpAnswerBody.Streamed streamed, CappedCaptureStream captured, CancellationToken cancellationToken)
    {
        using var cut = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            await streamed.WriteAsync(
                async (piece, token) =>
                {
                    await captured.WriteAsync(piece, token);
                    if (captured.IsTruncated)
                    {
                        await cut.CancelAsync();
                    }
                },
                cut.Token);
        }
        catch (OperationCanceledException) when (captured.IsTruncated)
        {
        }
    }
}

/// <summary>A body already read: bytes handed to the answerer as a body it may read once.</summary>
/// <param name="content">The body's bytes.</param>
/// <param name="stream">The HTTP/3 stream the outer or original request came on, or <see langword="null"/>.</param>
internal sealed class BufferedRequestBody(ReadOnlyMemory<byte> content, Http3RequestStream? stream = null) : IHttp3StreamRequestBody
{
    private bool isRead;

    /// <inheritdoc />
    public Http3RequestStream? Stream => stream;

    /// <inheritdoc />
    public bool IsAnnounced => !isRead && !content.IsEmpty;

    /// <inheritdoc />
    public long? AnnouncedLength => content.IsEmpty ? null : content.Length;

    /// <inheritdoc />
    public bool IsReadable => true;

    /// <inheritdoc />
    public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken)
    {
        bodyHash?.AppendData(content.Span);
        isRead = true;

        return Task.FromResult(HttpRequestBodyDiscardOutcome.Discarded);
    }

    /// <inheritdoc />
    public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        await destination.WriteAsync(content, cancellationToken);
        isRead = true;

        return HttpRequestBodyDiscardOutcome.Discarded;
    }
}
