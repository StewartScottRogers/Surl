using Surl.Hpack;

namespace Surl.Http2;

/// <summary>
/// One request stream of an HTTP/2 connection, as its <see cref="IHttp2StreamHandler"/> sees it
/// (ADR-0086, decision 1): the validated request head, the request body read piece by piece, and
/// the response written as header blocks, <c>DATA</c> and trailers, or a reset.
/// </summary>
/// <remarks>
/// Reading and writing are independent, so a response may start before the request body ends.
/// Header blocks and frames are written whole, never interleaved with another stream's, and
/// <c>DATA</c> only as the client's flow-control windows allow (RFC 9113 sections 4.3 and 6.9).
/// Writes are cut off by the connection's end; waits for window by the stream's too. Only a
/// farewell and a limit's refusal (<see cref="TryWriteLimitRefusalAsync"/>) have a write
/// deadline of their own.
/// </remarks>
public sealed class Http2RequestStream
{
    private readonly Http2Stream stream;
    private readonly Http2FrameWriter frames;
    private readonly Http2SendWindows windows;
    private readonly Func<Http2ErrorCode, string, Task> resetAsync;
    private readonly Func<Task> resetUnendedRequestAsync;
    private readonly Func<Task> abandonConnectionAsync;
    private readonly Func<bool> isConnectionEndedByServer;
    private readonly CancellationToken writeToken;
    private readonly CancellationToken exchangeToken;
    private readonly TimeProvider timeProvider;

    /// <summary>
    /// Wraps <paramref name="stream"/> for its handler.
    /// </summary>
    /// <param name="stream">The connection's own record of the stream.</param>
    /// <param name="head">The validated request head.</param>
    /// <param name="frames">Writes the connection's frames.</param>
    /// <param name="windows">The connection's send windows.</param>
    /// <param name="resetAsync">Resets the stream through the connection, with a reason for its log.</param>
    /// <param name="resetUnendedRequestAsync">Sends <c>RST_STREAM</c> <c>NO_ERROR</c> when the client's half is still open and none was sent for that.</param>
    /// <param name="abandonConnectionAsync">Ends the connection with nothing more written, once a limit's refusal is given up on.</param>
    /// <param name="isConnectionEndedByServer">Whether the server itself ended the connection: a connection error answered with <c>GOAWAY</c>, or a limit's refusal given up on.</param>
    /// <param name="writeToken">Cuts every write off: the connection's end, or it giving up on a limit's close.</param>
    /// <param name="exchangeToken">The exchange's cancellation, which <see cref="IsExchangeCancelled"/> reports.</param>
    /// <param name="timeProvider">The exchange's clock, which times a farewell's and a limit refusal's write deadline.</param>
    internal Http2RequestStream(
        Http2Stream stream,
        Http2RequestHead head,
        Http2FrameWriter frames,
        Http2SendWindows windows,
        Func<Http2ErrorCode, string, Task> resetAsync,
        Func<Task> resetUnendedRequestAsync,
        Func<Task> abandonConnectionAsync,
        Func<bool> isConnectionEndedByServer,
        CancellationToken writeToken,
        CancellationToken exchangeToken,
        TimeProvider timeProvider)
    {
        this.stream = stream;
        Head = head;
        this.frames = frames;
        this.windows = windows;
        this.resetAsync = resetAsync;
        this.resetUnendedRequestAsync = resetUnendedRequestAsync;
        this.abandonConnectionAsync = abandonConnectionAsync;
        this.isConnectionEndedByServer = isConnectionEndedByServer;
        this.writeToken = writeToken;
        this.exchangeToken = exchangeToken;
        this.timeProvider = timeProvider;
    }

    /// <summary>The stream identifier, odd.</summary>
    public int Id => stream.Id;

    /// <summary>The request head: pseudo-header fields and regular fields, decoded and validated.</summary>
    public Http2RequestHead Head { get; }

    /// <summary>Whether the request's <c>HEADERS</c> left the stream open for a body.</summary>
    public bool IsRequestBodyAnnounced => stream.Body.IsAnnounced;

    /// <summary>
    /// Whether the client may still send <c>DATA</c>: it has not ended its half of the stream,
    /// reset it, or closed the connection.
    /// </summary>
    public bool IsRequestBodyStillArriving => stream.Body.IsStillArriving;

    /// <summary>Whether the client reset the stream or closed the connection before ending the body.</summary>
    public bool HasRequestBodyEndedEarly => stream.Body.HasEndedEarly;

    /// <summary>
    /// Whether an <c>RST_STREAM</c> closed the stream, the client's or the server's, even one after the client ended its
    /// half: no <c>HEADERS</c>, <c>DATA</c>, <c>WINDOW_UPDATE</c> or <c>RST_STREAM</c> is written on it from then on
    /// (RFC 9113 sections 5.1 and 5.4.2).
    /// </summary>
    public bool IsClosedByRstStream => stream.IsClosedByRstStream;

    /// <summary>
    /// Whether the body, read to its end, did not add up to the request's <c>content-length</c>:
    /// the request is malformed (RFC 9113 section 8.1.1), which a handler answers with
    /// <see cref="ResetAsync"/> <see cref="Http2ErrorCode.ProtocolError"/>.
    /// </summary>
    public bool HasContentLengthMismatch => stream.Body.HasContentLengthMismatch;

    /// <summary>
    /// Reads the next piece of the request body, first giving the client back the window the
    /// piece read before took, unless an <c>RST_STREAM</c> has closed the stream (<see cref="IsClosedByRstStream"/>).
    /// </summary>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>The next piece, or <see langword="null"/> once the body has ended, whole or early.</returns>
    public Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken) => stream.Body.ReadAsync(cancellationToken);

    /// <summary>
    /// Writes one header block on the stream: <c>HEADERS</c> and, past one frame, <c>CONTINUATION</c>s.
    /// </summary>
    /// <param name="fields">The fields, pseudo-header fields first, names lowercase.</param>
    /// <param name="endStream">Whether the block ends the stream.</param>
    /// <returns>A task that completes when the block is written.</returns>
    /// <exception cref="OperationCanceledException">The connection ended, or an <c>RST_STREAM</c> closed the stream (<see cref="IsClosedByRstStream"/>) and nothing is written.</exception>
    public Task WriteHeadersAsync(IEnumerable<HpackHeaderField> fields, bool endStream) =>
        WriteHeaderBlockAsync(fields, endStream, writeToken);

    /// <summary>
    /// Writes <paramref name="data"/> as <c>DATA</c> frames, waiting for window as needed; with
    /// <paramref name="endStream"/>, the last frame ends the stream, an empty one when
    /// <paramref name="data"/> is empty.
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <param name="endStream">Whether the last frame ends the stream.</param>
    /// <returns>A task that completes when every byte is written.</returns>
    /// <exception cref="OperationCanceledException">The stream or the connection ended, or an <c>RST_STREAM</c> closed the stream (<see cref="IsClosedByRstStream"/>), and no more is written.</exception>
    /// <exception cref="IOException">The client closed before granting the window the bytes need.</exception>
    public async Task WriteDataAsync(ReadOnlyMemory<byte> data, bool endStream)
    {
        if (data.IsEmpty)
        {
            if (!await frames.TryWriteStreamFrameAsync(new Http2DataFrame(Id, [], endStream), () => stream.IsClosedByRstStream, writeToken))
            {
                throw new OperationCanceledException($"Stream {Id} was closed by RST_STREAM before its DATA was sent.");
            }

            return;
        }

        await using var body = CreateResponseBodyStream(endStream ? data.Length : long.MaxValue);
        await body.WriteAsync(data);
    }

    /// <summary>
    /// Writes the trailers: a header block whose <c>HEADERS</c> carries <c>END_STREAM</c>, after
    /// the <c>DATA</c> (RFC 9113 section 8.1).
    /// </summary>
    /// <param name="fields">The trailer fields, names lowercase, no pseudo-header fields.</param>
    /// <returns>A task that completes when the trailers are written.</returns>
    /// <exception cref="OperationCanceledException">The connection ended, or an <c>RST_STREAM</c> closed the stream and nothing is written.</exception>
    public Task WriteTrailersAsync(IEnumerable<HpackHeaderField> fields) => WriteHeadersAsync(fields, endStream: true);

    /// <summary>
    /// Creates the stream a response body of <paramref name="bodyLength"/> bytes is written to as
    /// <c>DATA</c>; the frame that completes it ends the stream.
    /// </summary>
    /// <param name="bodyLength">The body's length, which the response's <c>content-length</c> announced.</param>
    /// <returns>The write-only body stream.</returns>
    public Http2DataStream CreateResponseBodyStream(long bodyLength) =>
        new(frames, windows, Id, bodyLength, stream.Token, writeToken, () => stream.IsClosedByRstStream);

    /// <summary>
    /// Resets the stream with <c>RST_STREAM</c> <paramref name="code"/>: the request body ends
    /// early and anything still writing on the stream is cut off. Once an <c>RST_STREAM</c> has closed the stream
    /// (<see cref="IsClosedByRstStream"/>) this does nothing: one is not answered with another (RFC 9113 section 5.4.2).
    /// </summary>
    /// <param name="code">The error code.</param>
    /// <param name="reason">Why, for the exchange log; never sent.</param>
    /// <returns>A task that completes when the reset is written.</returns>
    /// <exception cref="OperationCanceledException">The connection ended.</exception>
    public Task ResetAsync(Http2ErrorCode code, string reason) =>
        stream.IsClosedByRstStream ? Task.CompletedTask : resetAsync(code, reason);

    /// <summary>
    /// Writes a limit's refusal on the stream within
    /// <see cref="Http2ConnectionServer.FarewellWriteDeadline"/> of this call, on the exchange's
    /// clock (ADR-0006, section 5 and amendment 7): what <paramref name="writeAsync"/> writes,
    /// then, while the client's half is still open, <c>RST_STREAM</c> <c>NO_ERROR</c>. Past the
    /// deadline - a client that stopped reading or grants no window - the refusal is given up on
    /// and the whole connection is abandoned: every stream is cut off, nothing more is written, and
    /// the connection server returns without aborting the connection.
    /// </summary>
    /// <param name="writeAsync">Writes the refusal on this stream, ending the server's half.</param>
    /// <returns><see langword="false"/> when the deadline passed first; the caller notes it in the exchange log.</returns>
    /// <exception cref="OperationCanceledException">The stream or the connection ended first.</exception>
    /// <exception cref="IOException">The client closed before granting the window the bytes need, or the connection failed.</exception>
    public async Task<bool> TryWriteLimitRefusalAsync(Func<Task> writeAsync)
    {
        ArgumentNullException.ThrowIfNull(writeAsync);
        using var deadline = new CancellationTokenSource(Http2ConnectionServer.FarewellWriteDeadline, timeProvider);
        using var deadlineOrConnectionEnd = CancellationTokenSource.CreateLinkedTokenSource(writeToken, deadline.Token);
        try
        {
            // The wait is cut off too, even for a write that takes no token.
            await WriteWholeRefusalAsync(writeAsync).WaitAsync(deadlineOrConnectionEnd.Token);

            return true;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !writeToken.IsCancellationRequested)
        {
            await abandonConnectionAsync();

            return false;
        }
    }

    /// <summary>
    /// Whether the exchange was cancelled - shutdown, the idle timeout or the maximum duration
    /// (ADR-0059) - which cuts every other write on the connection off. A handler that catches
    /// the cancellation may then end its stream once with <see cref="WriteFarewellTrailersAsync"/>
    /// or <see cref="WriteFarewellResetAsync"/>, before the connection's farewell <c>GOAWAY</c>.
    /// </summary>
    public bool IsExchangeCancelled => exchangeToken.IsCancellationRequested;

    /// <summary>
    /// Whether the server itself ended the connection - a connection error answered with <c>GOAWAY</c>,
    /// or a limit's refusal given up on - so a cancelled stream was not cancelled by the client.
    /// </summary>
    public bool IsConnectionEndedByServer => isConnectionEndedByServer();

    /// <summary>
    /// Ends the stream after the exchange was cancelled with a header block whose <c>HEADERS</c>
    /// carries <c>END_STREAM</c>, written within <see cref="Http2ConnectionServer.FarewellWriteDeadline"/>
    /// of its own, since the exchange's cancellation already cuts every other write off.
    /// </summary>
    /// <param name="fields">The fields: trailers, or a whole Trailers-Only block with <c>:status</c> first.</param>
    /// <returns>A task that completes when the block is written.</returns>
    /// <exception cref="OperationCanceledException">The write did not finish within its deadline, or an <c>RST_STREAM</c> closed the stream and nothing is written.</exception>
    public async Task WriteFarewellTrailersAsync(IEnumerable<HpackHeaderField> fields)
    {
        using var deadline = new CancellationTokenSource(Http2ConnectionServer.FarewellWriteDeadline, timeProvider);
        await WriteHeaderBlockAsync(fields, endStream: true, deadline.Token);
    }

    /// <summary>
    /// Resets the stream with <c>RST_STREAM</c> <paramref name="code"/> after the exchange was
    /// cancelled, written within <see cref="Http2ConnectionServer.FarewellWriteDeadline"/> of its own.
    /// Once an <c>RST_STREAM</c> has closed the stream (<see cref="IsClosedByRstStream"/>) nothing is written.
    /// </summary>
    /// <param name="code">The error code.</param>
    /// <returns>A task that completes when the reset is written.</returns>
    /// <exception cref="OperationCanceledException">The write did not finish within its deadline.</exception>
    public async Task WriteFarewellResetAsync(Http2ErrorCode code)
    {
        if (stream.IsClosedByRstStream)
        {
            return;
        }

        stream.CloseByRstStream();
        using var deadline = new CancellationTokenSource(Http2ConnectionServer.FarewellWriteDeadline, timeProvider);
        await frames.WriteAsync(new Http2RstStreamFrame(Id, code), deadline.Token);
    }

    /// <summary>
    /// Ends the stream after the exchange was cancelled with one last <c>DATA</c> frame carrying
    /// <c>END_STREAM</c>, written within <see cref="Http2ConnectionServer.FarewellWriteDeadline"/> of its
    /// own. It never waits for window: the exchange's cancellation has stopped the connection reading, so
    /// no <c>WINDOW_UPDATE</c> can arrive, and the frame is written only when both the stream's and the
    /// connection's window hold all of <paramref name="data"/>.
    /// </summary>
    /// <param name="data">The last bytes, at most one frame (16384 bytes), not empty.</param>
    /// <returns><see langword="true"/> when the frame is written; <see langword="false"/> when nothing is written: the windows or the frame size cannot hold it, so the caller resets the stream instead, or an <c>RST_STREAM</c> already closed it (<see cref="IsClosedByRstStream"/>).</returns>
    /// <exception cref="OperationCanceledException">The write did not finish within its deadline.</exception>
    public async Task<bool> TryWriteFarewellDataAsync(ReadOnlyMemory<byte> data)
    {
        if (data.IsEmpty || data.Length > Http2FrameWriter.MaxPayloadLength || !windows.TryTake(Id, data.Length))
        {
            return false;
        }

        using var deadline = new CancellationTokenSource(Http2ConnectionServer.FarewellWriteDeadline, timeProvider);
        return await frames.TryWriteStreamFrameAsync(new Http2DataFrame(Id, data.ToArray(), EndStream: true), () => stream.IsClosedByRstStream, deadline.Token);
    }

    private async Task WriteHeaderBlockAsync(IEnumerable<HpackHeaderField> fields, bool endStream, CancellationToken cancellationToken)
    {
        if (!await frames.TryWriteHeaderBlockAsync(Id, fields, endStream, () => stream.IsClosedByRstStream, cancellationToken))
        {
            throw new OperationCanceledException($"Stream {Id} was closed by RST_STREAM before its header block was sent.");
        }
    }

    private async Task WriteWholeRefusalAsync(Func<Task> writeAsync)
    {
        await writeAsync();
        await resetUnendedRequestAsync();
    }
}
