using Surl.Hpack;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// One gRPC call's request and response as the server sees them, whichever HTTP version carries
/// them (ADR-0116 decisions 4 and 13): an HTTP/2 stream or one HTTP/1.1 request on a connection.
/// A response is written as HTTP/2 does it - a header block, then <c>DATA</c> - and an HTTP/1.1
/// stream maps that onto a status line, fields and chunks.
/// </summary>
internal abstract class GrpcExchangeStream
{
    /// <summary>The request target: the <c>:path</c> over HTTP/2, the request-target over HTTP/1.1.</summary>
    public abstract string Target { get; }

    /// <summary>The request's fields, names lower-case, in the order received.</summary>
    public abstract IReadOnlyList<KeyValuePair<string, string>> Fields { get; }

    /// <summary>The HTTP version the call arrived over, as the exchange log names it: <c>HTTP/2</c> or <c>HTTP/1.1</c>.</summary>
    public abstract string VersionName { get; }

    /// <summary>What a note calls the stream: <c>Stream 1</c> over HTTP/2, <c>The HTTP/1.1 request</c> over HTTP/1.1.</summary>
    public abstract string Name { get; }

    /// <summary>Whether the client left before the request body ended.</summary>
    public abstract bool HasRequestBodyEndedEarly { get; }

    /// <summary>Whether the exchange was cancelled (shutdown, the idle timeout or the maximum duration).</summary>
    public abstract bool IsExchangeCancelled { get; }

    /// <summary>Whether the server itself ended the connection, so a cancelled call was not cancelled by the client.</summary>
    public abstract bool IsConnectionEndedByServer { get; }

    /// <summary>Reads the next piece of the request body; <see langword="null" /> at its end.</summary>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>The piece, or <see langword="null" />.</returns>
    public abstract Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken);

    /// <summary>Writes a header block: the response's, with <c>:status</c> first, or trailers.</summary>
    /// <param name="fields">The fields.</param>
    /// <param name="endStream">Whether the response ends with this block.</param>
    /// <returns>A task that completes when it is written.</returns>
    public abstract Task WriteHeadersAsync(IEnumerable<HpackHeaderField> fields, bool endStream);

    /// <summary>Writes body bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="endStream">Whether the response ends with them.</param>
    /// <returns>A task that completes when they are written.</returns>
    public abstract Task WriteDataAsync(ReadOnlyMemory<byte> data, bool endStream);

    /// <summary>Ends the call with no response (a fault's drop): a reset stream, or a closed connection.</summary>
    /// <returns>A task that completes when it is done.</returns>
    public abstract Task DropAsync();

    /// <summary>
    /// Writes a size limit's refusal within its write deadline.
    /// </summary>
    /// <param name="writeAsync">Writes the refusal.</param>
    /// <returns><see langword="false" /> when it was not written in time and the connection is closed without it.</returns>
    public abstract Task<bool> TryWriteLimitRefusalAsync(Func<Task> writeAsync);

    /// <summary>Ends the call after the exchange was cancelled with a header block.</summary>
    /// <param name="fields">The fields: trailers, or a whole Trailers-Only block with <c>:status</c> first.</param>
    /// <returns>A task that completes when it is written.</returns>
    public abstract Task WriteFarewellTrailersAsync(IEnumerable<HpackHeaderField> fields);

    /// <summary>Ends the call after the exchange was cancelled with its last body bytes, or by cutting the response off where there is no way to write them (HTTP/2 has no flow-control window left for them).</summary>
    /// <param name="data">The last bytes: a gRPC-Web trailers frame.</param>
    /// <returns>A task that completes when it is done.</returns>
    public abstract Task WriteFarewellBodyAsync(ReadOnlyMemory<byte> data);

    /// <summary>Ends the call after the exchange was cancelled by cutting its response off.</summary>
    /// <returns>A task that completes when it is done.</returns>
    public abstract Task WriteFarewellResetAsync();
}
