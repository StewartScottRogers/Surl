using System.Text;
using Surl.Hpack;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// A gRPC-Web call on one HTTP/1.1 request (ADR-0116 decision 13). Its request body was read whole before
/// the call runs; its response is written as the header block and <c>DATA</c> the call writes, mapped onto
/// HTTP/1.1: a header block ending the stream is a <c>200</c> with <c>Content-Length: 0</c> (Trailers-Only),
/// one that does not is a <c>200</c> with <c>Transfer-Encoding: chunked</c>, and each piece of <c>DATA</c>
/// is one chunk, the last ending the body.
/// </summary>
internal sealed class Http1GrpcExchangeStream : GrpcExchangeStream
{
    private static readonly byte[] LastChunk = "0\r\n\r\n"u8.ToArray();

    private readonly IConnection connection;
    private readonly ExchangeContext context;
    private readonly byte[] requestBody;
    private readonly bool isRequestBodyPastTheLimit;
    private bool hasReadBody;

    /// <summary>
    /// Creates the call on <paramref name="head" />, whose body has been read.
    /// </summary>
    /// <param name="connection">The connection the response is written to.</param>
    /// <param name="context">The exchange: its token and clock.</param>
    /// <param name="head">The request head.</param>
    /// <param name="body">The request body, read whole.</param>
    /// <param name="isBodyPastTheLimit">Whether <paramref name="body" /> is only the start of a body past the limit.</param>
    public Http1GrpcExchangeStream(IConnection connection, ExchangeContext context, HttpRequestHead head, byte[] body, bool isBodyPastTheLimit)
    {
        this.connection = connection;
        this.context = context;
        requestBody = body;
        isRequestBodyPastTheLimit = isBodyPastTheLimit;
        Target = head.RequestTarget;
        Fields = [.. head.Fields.Select(field => new KeyValuePair<string, string>(field.Name.ToLowerInvariant(), field.Value))];
        IsClosingAfterResponse = isBodyPastTheLimit
            || head.GetFieldValues("Connection").Any(value => value.Split(',').Any(token => token.Trim().Equals("close", StringComparison.OrdinalIgnoreCase)));
    }

    /// <inheritdoc />
    public override string Target { get; }

    /// <inheritdoc />
    public override IReadOnlyList<KeyValuePair<string, string>> Fields { get; }

    /// <inheritdoc />
    public override string VersionName => "HTTP/1.1";

    /// <inheritdoc />
    public override string Name => "The HTTP/1.1 request";

    /// <inheritdoc />
    public override bool HasRequestBodyEndedEarly => false;

    /// <inheritdoc />
    public override bool IsExchangeCancelled => context.CancellationToken.IsCancellationRequested;

    /// <inheritdoc />
    public override bool IsConnectionEndedByServer => false;

    /// <summary>Whether the connection must close once the response is written: the client asked, or the body was not all read.</summary>
    public bool IsClosingAfterResponse { get; }

    /// <summary>Whether the response was written whole, so the connection can serve another request.</summary>
    public bool IsResponseComplete { get; private set; }

    /// <inheritdoc />
    public override Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken)
    {
        if (hasReadBody)
        {
            return Task.FromResult<byte[]?>(null);
        }

        hasReadBody = true;
        if (isRequestBodyPastTheLimit)
        {
            throw new GrpcCallException(GrpcStatus.CallLargerThanTheLimit);
        }

        return Task.FromResult<byte[]?>(requestBody);
    }

    /// <inheritdoc />
    public override Task WriteHeadersAsync(IEnumerable<HpackHeaderField> fields, bool endStream) =>
        WriteAsync(Head(fields, endStream), endStream, context.CancellationToken);

    /// <inheritdoc />
    public override Task WriteDataAsync(ReadOnlyMemory<byte> data, bool endStream) =>
        WriteAsync(Chunk(data.Span, endStream), endStream, context.CancellationToken);

    /// <inheritdoc />
    public override Task DropAsync()
    {
        connection.Abort();

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task<bool> TryWriteLimitRefusalAsync(Func<Task> writeAsync)
    {
        await writeAsync();

        return true;
    }

    /// <inheritdoc />
    public override async Task WriteFarewellTrailersAsync(IEnumerable<HpackHeaderField> fields)
    {
        using var deadline = new CancellationTokenSource(Http2ConnectionServer.FarewellWriteDeadline, context.TimeProvider);
        await WriteAsync(Head(fields, endStream: true), endStream: true, deadline.Token);
    }

    /// <inheritdoc />
    public override async Task WriteFarewellBodyAsync(ReadOnlyMemory<byte> data)
    {
        using var deadline = new CancellationTokenSource(Http2ConnectionServer.FarewellWriteDeadline, context.TimeProvider);
        await WriteAsync(Chunk(data.Span, endStream: true), endStream: true, deadline.Token);
    }

    /// <inheritdoc />
    public override Task WriteFarewellResetAsync() => DropAsync();

    private async Task WriteAsync(byte[] bytes, bool endStream, CancellationToken cancellationToken)
    {
        await connection.WriteAsync(bytes, cancellationToken);
        IsResponseComplete = endStream;
    }

    // The header block is always a 200 with :status first (Surl.Http2's mapping); the rest are written as given.
    private byte[] Head(IEnumerable<HpackHeaderField> fields, bool endStream)
    {
        var head = new HttpResponseHead(HttpStatus.Ok);
        foreach (var field in fields.Where(field => field.Name != ":status"))
        {
            head.AddField(field.Name, field.Value);
        }

        head.AddField(endStream ? "Content-Length" : "Transfer-Encoding", endStream ? "0" : "chunked");
        head.AddField("Connection", IsClosingAfterResponse ? "close" : null);
        return head.ToBytes();
    }

    private byte[] Chunk(ReadOnlySpan<byte> data, bool endStream)
    {
        var bytes = new List<byte>();
        if (!data.IsEmpty)
        {
            bytes.AddRange(Encoding.ASCII.GetBytes(data.Length.ToString("x", System.Globalization.CultureInfo.InvariantCulture) + "\r\n"));
            bytes.AddRange(data.ToArray());
            bytes.AddRange("\r\n"u8.ToArray());
        }

        if (endStream)
        {
            bytes.AddRange(LastChunk);
        }

        return [.. bytes];
    }
}
