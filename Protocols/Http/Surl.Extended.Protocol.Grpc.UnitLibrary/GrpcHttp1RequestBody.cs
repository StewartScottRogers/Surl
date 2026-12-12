using System.Globalization;
using System.Text;
using Surl.HttpMessage;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// A gRPC-Web request's whole body, read from an HTTP/1.1 connection before the call runs (ADR-0116
/// decision 13): a <c>Content-Length</c> body, or a chunked one decoded as RFC 9112 section 7.1 says.
/// </summary>
internal sealed class GrpcHttp1RequestBody
{
    private const int LongestChunkSizeLine = 1024;
    private const int LongestTrailerLine = 8192;
    private const int ReadPieceLength = 16384;

    private GrpcHttp1RequestBody(GrpcHttp1RequestBodyOutcome outcome, byte[] bytes)
    {
        Outcome = outcome;
        Bytes = bytes;
    }

    /// <summary>How the read ended.</summary>
    public GrpcHttp1RequestBodyOutcome Outcome { get; }

    /// <summary>The body's bytes: all of them, or the first <c>limit + 1</c> when the outcome is <see cref="GrpcHttp1RequestBodyOutcome.PastTheLimit" />.</summary>
    public byte[] Bytes { get; }

    /// <summary>
    /// Reads the body <paramref name="framing" /> declares.
    /// </summary>
    /// <param name="reader">The connection's reader, standing just after the request head.</param>
    /// <param name="framing">The framing the head declares: none, <c>Content-Length</c> or chunked.</param>
    /// <param name="limit">The most bytes to take; one more is read to show the body is past it.</param>
    /// <param name="cancellationToken">Cuts the read off.</param>
    /// <returns>The body and how the read ended.</returns>
    public static async Task<GrpcHttp1RequestBody> ReadAsync(
        HttpConnectionReader reader,
        HttpRequestBodyFraming framing,
        int limit,
        CancellationToken cancellationToken)
    {
        var body = new MemoryStream();
        var outcome = framing.Kind == HttpRequestBodyFramingKind.Chunked
            ? await ReadChunkedAsync(reader, body, limit, cancellationToken)
            : await ReadBytesAsync(reader, body, framing.ContentLength, limit, cancellationToken);

        return new GrpcHttp1RequestBody(outcome, body.ToArray());
    }

    // Takes up to length bytes, stopping once the body holds limit + 1. A zero length is no body.
    private static async Task<GrpcHttp1RequestBodyOutcome> ReadBytesAsync(
        HttpConnectionReader reader,
        MemoryStream body,
        long length,
        int limit,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[ReadPieceLength];
        var remaining = length;
        while (remaining > 0)
        {
            var wanted = (int)Math.Min(Math.Min(remaining, buffer.Length), limit + 1L - body.Length);
            var read = await reader.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken);
            if (read == 0)
            {
                return GrpcHttp1RequestBodyOutcome.ClientLeft;
            }

            body.Write(buffer, 0, read);
            remaining -= read;
            if (body.Length > limit)
            {
                return GrpcHttp1RequestBodyOutcome.PastTheLimit;
            }
        }

        return GrpcHttp1RequestBodyOutcome.Complete;
    }

    private static async Task<GrpcHttp1RequestBodyOutcome> ReadChunkedAsync(
        HttpConnectionReader reader,
        MemoryStream body,
        int limit,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(LongestChunkSizeLine, cancellationToken);
            if (line is null || !TryReadChunkSize(line, out var size))
            {
                return GrpcHttp1RequestBodyOutcome.Malformed;
            }

            if (size == 0)
            {
                return await ReadTrailerSectionAsync(reader, cancellationToken);
            }

            var outcome = await ReadBytesAsync(reader, body, size, limit, cancellationToken);
            if (outcome != GrpcHttp1RequestBodyOutcome.Complete)
            {
                return outcome;
            }

            var end = await reader.ReadLineAsync(2, cancellationToken);
            if (end is not [(byte)'\r'])
            {
                return GrpcHttp1RequestBodyOutcome.Malformed;
            }
        }
    }

    // chunk-size [ chunk-ext ] CRLF: hexadecimal digits, then anything after a semicolon is an extension.
    private static bool TryReadChunkSize(byte[] line, out long size)
    {
        size = 0;
        var text = Encoding.ASCII.GetString(line);
        var endOfSize = text.IndexOf(';', StringComparison.Ordinal);
        var digits = (endOfSize < 0 ? text : text[..endOfSize]).TrimEnd('\r');

        return digits.Length is > 0 and <= 15 && long.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out size);
    }

    // The trailer section ends at an empty line; its fields are read and dropped.
    private static async Task<GrpcHttp1RequestBodyOutcome> ReadTrailerSectionAsync(HttpConnectionReader reader, CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(LongestTrailerLine, cancellationToken);
            if (line is null)
            {
                return GrpcHttp1RequestBodyOutcome.Malformed;
            }

            if (line is [(byte)'\r'] or [])
            {
                return GrpcHttp1RequestBodyOutcome.Complete;
            }
        }
    }
}
