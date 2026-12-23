using System.Buffers.Binary;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// Exchanges frames with the client once the <c>101</c> is written (ADR-0071 decisions 4 to 7):
/// sends the file or directory listing the request path names, or echoes every client message
/// under <c>--ws-echo</c>, answers every client frame, and closes.
/// </summary>
/// <remarks>
/// <para>
/// A frame read is pending while the exchange is open, except while the frame last read is being
/// answered, so client frames are answered between the frames surl sends: a <c>PING</c> with a
/// <c>PONG</c> carrying its payload, a
/// <c>CLOSE</c> with a <c>CLOSE</c> echoing its code (the message being sent stops after the
/// current frame), and a frame or message RFC 6455 makes invalid with a <c>CLOSE</c> carrying
/// <c>1002</c>, <c>1007</c> or <c>1009</c>. A <c>PONG</c> is ignored, and a data message is
/// discarded unless the exchange echoes. While a message is echoed, the next client frame is
/// answered once the echo is sent.
/// </para>
/// <para>
/// A message surl sends is split into frames of at most <see cref="MaxFramePayloadBytes"/>
/// payload bytes: a file as binary, a listing as text (each entry's name, <c>/</c> after a
/// directory, then LF), an echo with the client's opcode. A file is read one frame's bytes at a
/// time; one that cannot be read is answered <c>CLOSE</c> <c>1011</c>. After the entry comes an
/// empty <c>CLOSE</c>, since upstream curl writes a <c>CLOSE</c>'s code into its output.
/// </para>
/// <para>
/// After its <c>CLOSE</c> surl half-closes and lingers for at most one second, never waiting for a
/// <c>CLOSE</c> answer. An exchange cancelled for a limit - its idle timeout or maximum duration -
/// is answered <c>CLOSE</c> <c>1001</c>, written and lingered on ADR-0059's own deadlines; one
/// cancelled at shutdown ends with nothing more written.
/// </para>
/// <para>
/// A chosen subprotocol's session sends through <see cref="SendTextAsync"/>, which says whether every
/// frame of its message was written: a close decided before the last frame, or the half-close, drops
/// the rest and answers <see cref="WebSocketSendOutcome.NotTakenWhole"/>, as does a stream the client closed to
/// further writes before the exchange saw it end (<see cref="IWebSocketTransport.WriteAsync"/>).
/// </para>
/// <para>
/// A <c>CLOSE</c> <c>1009</c> has one second, from when surl reads the violation, for the data frame
/// still being written ahead of it, the <c>CLOSE</c> and the completion of writes (ADR-0006 section
/// 5 and amendment 3). Past it, or if the idle timeout or maximum duration comes first, surl gives
/// up on them, writes nothing more - no <c>1001</c> either - does not linger and does not abort.
/// </para>
/// <para>
/// So that a violation is read while a write stalls, client frames are read on while a data frame of
/// a file or listing is written, up to the first <c>PING</c>. That <c>PING</c> and the frames behind
/// it are left until the write ended; after the message's last data frame they are not answered. A
/// <c>CLOSE</c> or a protocol error read during a data frame decides surl's <c>CLOSE</c>, even
/// during the last one. While a <c>PONG</c> or an echo is written no frame is read. An exchange
/// whose write stalls with a violation still unread is ended by its idle timeout or maximum
/// duration. A client that stops reading but whose frames are still being read is not idle
/// (ADR-0006 section 1); the maximum duration still ends its exchange.
/// </para>
/// </remarks>
internal sealed class WebSocketExchange : IDisposable, IWebSocketMessageSender
{
    /// <summary>The most payload bytes one frame surl sends holds (ADR-0071 decision 4).</summary>
    public const int MaxFramePayloadBytes = 65536;

    /// <summary>
    /// How long the <c>CLOSE</c> a limit is answered with may take to write: <c>1001</c> after the
    /// idle timeout or maximum duration (ADR-0059 decision 3), and <c>1009</c> from the violation,
    /// with what is queued ahead of it and the completion of writes (ADR-0006 section 5).
    /// </summary>
    public static readonly TimeSpan LimitCloseWriteDeadline = TimeSpan.FromSeconds(1);

    // The longest header a client frame can have: two bytes, a 64-bit length and a masking key.
    // The frame reader counts it in its limit; --max-message bounds the payload alone.
    private const int MaxClientFrameHeaderBytes = 14;

    private const ushort GoingAway = 1001;
    private const ushort ProtocolError = 1002;
    private const ushort InvalidPayload = 1007;
    private const ushort MessageTooBig = 1009;
    private const ushort InternalError = 1011;

    private static readonly byte[] EmptyCloseFrame = WebSocketFrameEncoder.EncodeFrame(true, WebSocketOpcode.Close, []);

    private static readonly byte[] GoingAwayCloseFrame = WebSocketFrameEncoder.EncodeClose(GoingAway, "");

    // Why each frame RFC 6455 makes invalid whatever the server wants is answered 1002.
    private static readonly Dictionary<WebSocketFrameReadOutcome, string> ProtocolErrorsInFrames = new()
    {
        [WebSocketFrameReadOutcome.ConnectionClosedMidFrame] = "the client closed the connection partway through a frame",
        [WebSocketFrameReadOutcome.ReservedOpcode] = "a client frame has a reserved opcode",
        [WebSocketFrameReadOutcome.FragmentedControlFrame] = "a client control frame is fragmented",
        [WebSocketFrameReadOutcome.ControlFramePayloadTooLong] = "a client control frame's payload is over 125 bytes",
        [WebSocketFrameReadOutcome.PayloadLengthNotMinimal] = "a client frame's payload length is not in its shortest form",
        [WebSocketFrameReadOutcome.PayloadLengthMostSignificantBitSet] = "a client frame's 64-bit payload length has its top bit set",
        [WebSocketFrameReadOutcome.ClosePayloadOneByte] = "a client CLOSE's payload is one byte",
        [WebSocketFrameReadOutcome.CloseCodeNotAllowed] = "a client CLOSE carries a code not allowed on the wire",
    };

    private readonly IWebSocketTransport connection;
    private readonly ExchangeContext context;
    private readonly ContentStore contentStore;
    private readonly WebSocketFrameReader frameReader;
    private readonly WebSocketMessageReassembler reassembler;
    private readonly CancellationTokenSource readCancellation;

    // Cancels data frames and the CLOSE: with the exchange, or once they are given up on.
    private readonly CancellationTokenSource writeCancellation;

    // The chosen subprotocol's session; null when the upgrade chose none.
    private IWebSocketSubprotocolSession? session;

    // Writes one frame group at a time: a subprotocol session sends from its own tasks as well as
    // from the exchange's.
    private readonly SemaphoreSlim writeGate = new(1, 1);

    // Completed once a close is decided by anyone, so a wait for a client frame ends.
    private readonly TaskCompletionSource closeDecided = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The client frame being read; null once the client closed its end or surl stopped reading.
    private Task<WebSocketFrameReadResult>? pendingRead;

    // The CLOSE surl ends with, once it is decided.
    private byte[]? closeFrame;

    // The CLOSE 1009's write deadline, running from the violation; null while no limit was passed.
    private CancellationTokenSource? messageTooBigDeadline;

    // Set, holding the write gate, once surl's half of the connection is being ended: no message
    // frame is written after it, whether or not a CLOSE was decided.
    private bool serverHalfEnded;

    // Set once that deadline, or the exchange's limit, came with a write unfinished: nothing more
    // is written.
    private bool gaveUpWriting;

    /// <summary>
    /// Creates the exchange that follows one <c>101</c>.
    /// </summary>
    /// <param name="transport">What frames are read from and written to: an HTTP/1.1 connection after the <c>101</c>, or an HTTP/2 stream.</param>
    /// <param name="context">The exchange: its clock, limits, log and cancellation.</param>
    /// <param name="contentStore">Where the served file or directory is read.</param>
    public WebSocketExchange(IWebSocketTransport transport, ExchangeContext context, ContentStore contentStore)
    {
        connection = transport;
        this.context = context;
        this.contentStore = contentStore;
        var maxMessageBytes = context.Limits.MaxMessageBytes;
        frameReader = new WebSocketFrameReader(transport.ReadAsync, maxMessageBytes == 0 ? 0 : maxMessageBytes + MaxClientFrameHeaderBytes);
        reassembler = new WebSocketMessageReassembler(maxMessageBytes);
        readCancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        writeCancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
    }

    /// <summary>
    /// Sends <paramref name="entry"/>, or echoes every client message when it is
    /// <see langword="null"/>, answering client frames throughout, then closes.
    /// </summary>
    /// <param name="entry">The file or directory to send; <see langword="null"/> under <c>--ws-echo</c> or when a subprotocol was chosen.</param>
    /// <param name="subprotocolSession">
    /// The session of the subprotocol the upgrade chose, which then answers every client message
    /// instead of an echo (ADR-0225 decision 2); <see langword="null"/> when none was chosen.
    /// </param>
    /// <returns>A task that completes when the exchange is over.</returns>
    /// <exception cref="OperationCanceledException">The exchange was cancelled at shutdown, or during the lingering close.</exception>
    public async Task RunAsync(WebSocketServedEntry? entry, IWebSocketSubprotocolSession? subprotocolSession = null)
    {
        session = subprotocolSession;

        // Disposed in reverse order: the session stops sending, then what its end changed is stored.
        await using var storesItsEnd = subprotocolSession as IAsyncDisposable;
        using var endsWithTheExchange = subprotocolSession;
        StartReading();
        try
        {
            await (entry is null ? EchoMessagesAsync() : SendEntryAsync(entry));
        }
        catch (OperationCanceledException) when (context.IsCancelledForALimit)
        {
            await StopReadingAsync();
            await SayGoodbyeAtALimitAsync();

            return;
        }
        catch (IOException failure)
        {
            context.Log.Note($"The connection failed ({failure.Message}).");
            await StopReadingAsync();

            return;
        }

        subprotocolSession?.Dispose();
        await CloseAsync();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // Not the write gate: a session send may still wait on it, to be told its message was not taken,
        // and a SemaphoreSlim whose wait handle was never asked for holds nothing to release.
        readCancellation.Dispose();
        writeCancellation.Dispose();
        messageTooBigDeadline?.Dispose();
    }

    // Answers every client message until a CLOSE is decided: by the chosen subprotocol's session,
    // or, when there is none, by sending the message back.
    private async Task EchoMessagesAsync()
    {
        while (closeFrame is null && pendingRead is { } read && await Task.WhenAny(read, closeDecided.Task) == read)
        {
            await AnswerAsync(await read, echoes: true);
        }
    }

    /// <inheritdoc/>
    public async Task<WebSocketSendOutcome> SendTextAsync(string text)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        await writeGate.WaitAsync(writeCancellation.Token);
        try
        {
            var sent = 0;
            do
            {
                var count = Math.Min(MaxFramePayloadBytes, payload.Length - sent);
                // Asked before every frame, holding the write gate: the one place that knows what was written.
                if (closeFrame is not null || serverHalfEnded)
                {
                    return WebSocketSendOutcome.NotTakenWhole;
                }

                var frame = WebSocketFrameEncoder.EncodeFrame(sent + count >= payload.Length, sent == 0 ? WebSocketOpcode.Text : WebSocketOpcode.Continuation, payload.AsSpan(sent, count));
                if (!await connection.WriteAsync(frame, writeCancellation.Token))
                {
                    return WebSocketSendOutcome.NotTakenWhole;
                }

                sent += count;
            }
            while (sent < payload.Length);

            return WebSocketSendOutcome.TakenWhole;
        }
        finally
        {
            writeGate.Release();
        }
    }

    /// <inheritdoc/>
    public void Close(ushort closeCode, string reason)
    {
        if (closeFrame is not null)
        {
            return;
        }

        var frame = WebSocketFrameEncoder.EncodeClose(closeCode, reason);
        context.Log.Note($"Closing with {closeCode}: {reason}");
        closeFrame = frame;
        closeDecided.TrySetResult();
    }

    private Task AnswerCompleteMessageAsync(WebSocketMessage message, bool echoes)
    {
        if (session is not null)
        {
            return session.ReceiveMessageAsync(message, context.CancellationToken);
        }

        return echoes ? EchoAsync(message) : Task.CompletedTask;
    }

    private async Task SendEntryAsync(WebSocketServedEntry entry)
    {
        var (opcode, length, readSlice) = entry.Status.Kind == ContentEntryKind.File
            ? (WebSocketOpcode.Binary, entry.Status.Length.GetValueOrDefault(), FileSliceReader(entry))
            : ListingMessage(entry);
        var (bytesSent, framesSent) = await SendMessageAsync(opcode, length, readSlice, answersClientFramesBetween: true);
        context.Log.Note($"Sent {bytesSent} bytes of {entry.Path} as a {(opcode == WebSocketOpcode.Binary ? "binary" : "text")} message in {framesSent} frames");
        closeFrame ??= EmptyCloseFrame;
    }

    // A listing is one text message: each entry's name, "/" after a directory, then LF.
    private (WebSocketOpcode Opcode, long Length, Func<long, int, Task<ReadOnlyMemory<byte>?>> ReadSlice) ListingMessage(WebSocketServedEntry entry)
    {
        var listing = contentStore.ListDirectory(entry.Mapping, context.CancellationToken);
        var text = Encoding.UTF8.GetBytes(string.Concat(listing.Entries.Select(listed =>
            listed.Kind == ContentEntryKind.Directory ? $"{listed.Name}/\n" : $"{listed.Name}\n")));

        return (WebSocketOpcode.Text, text.Length, InMemorySliceReader(text));
    }

    private Func<long, int, Task<ReadOnlyMemory<byte>?>> FileSliceReader(WebSocketServedEntry entry) =>
        (offset, count) => ReadFileSliceAsync(entry, offset, count);

    private static Func<long, int, Task<ReadOnlyMemory<byte>?>> InMemorySliceReader(byte[] payload) =>
        (offset, count) => Task.FromResult<ReadOnlyMemory<byte>?>(payload.AsMemory((int)offset, count));

    // One frame's bytes of the file; null, with the CLOSE 1011 decided, when it cannot be read.
    private async Task<ReadOnlyMemory<byte>?> ReadFileSliceAsync(WebSocketServedEntry entry, long offset, int count)
    {
        var fileLength = entry.Status.Length.GetValueOrDefault();
        using var slice = new MemoryStream(count);
        try
        {
            await contentStore.CopyFileBytesAsync(entry.Mapping, ContentByteRange.Select(fileLength, offset, offset + count - 1), slice, context.CancellationToken);
        }
        catch (IOException failure)
        {
            context.Log.Note($"{entry.Path} could not be read ({failure.Message}).");
            CloseWith(InternalError, "its content-store file could not be read");

            return null;
        }

        return slice.GetBuffer().AsMemory(0, (int)slice.Length);
    }

    // Sends one message in frames of at most MaxFramePayloadBytes; returns the bytes and
    // frames sent, fewer when a CLOSE was decided first or a frame was given up on.
    private async Task<(long BytesSent, int FramesSent)> SendMessageAsync(
        WebSocketOpcode opcode, long length, Func<long, int, Task<ReadOnlyMemory<byte>?>> readSlice, bool answersClientFramesBetween)
    {
        long bytesSent = 0;
        var framesSent = 0;
        do
        {
            var count = (int)Math.Min(MaxFramePayloadBytes, length - bytesSent);
            if (await ReadNextFramePayloadAsync(bytesSent, count, readSlice, answersClientFramesBetween) is not { } bytes)
            {
                break;
            }

            var frame = WebSocketFrameEncoder.EncodeFrame(bytesSent + count >= length, framesSent == 0 ? opcode : WebSocketOpcode.Continuation, bytes.Span);
            if (!await TryWriteDataFrameAsync(frame))
            {
                break;
            }

            bytesSent += count;
            framesSent++;
        }
        while (bytesSent < length);

        return (bytesSent, framesSent);
    }

    // Writes one data frame; false when it was given up on because a CLOSE 1009 was due, or the stream takes no more.
    private async Task<bool> TryWriteDataFrameAsync(byte[] frame)
    {
        var write = connection.WriteAsync(frame, writeCancellation.Token).AsTask();
        await AnswerFramesReadDuringAsync(write);

        return await TryFinishWritingAsync(write) && await write;
    }

    // Reads on while a data frame is written, so a frame or message past --max-message starts the
    // CLOSE 1009's deadline even when the write stalls. Reading stops at a PING, whose PONG is a
    // second write, or a failed read; either is left until the write ended.
    private async Task AnswerFramesReadDuringAsync(Task write)
    {
        while (closeFrame is null && pendingRead is { } read && await Task.WhenAny(write, read) == read && read.IsCompletedSuccessfully)
        {
            var result = await read;
            if (result.Frame is { Opcode: WebSocketOpcode.Ping })
            {
                return;
            }

            await AnswerAsync(result, echoes: false);
        }
    }

    // Waits for a write to end; once a CLOSE 1009 is due, only until its deadline or the
    // exchange's limit, past which every write is given up on and false is returned, so no CLOSE
    // 1001 follows a decided 1009. Shutdown escapes. The wait is cut off too: a TLS close_notify
    // takes no token.
    private async Task<bool> TryFinishWritingAsync(Task write)
    {
        if (messageTooBigDeadline is not { } deadline)
        {
            await write;

            return true;
        }

        using var deadlineOrExchange = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, deadline.Token);
        try
        {
            await write.WaitAsync(deadlineOrExchange.Token);

            return true;
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested || context.IsCancelledForALimit)
        {
            var missed = context.IsCancelledForALimit
                ? "before the exchange reached its idle timeout or maximum duration"
                : $"within their {LimitCloseWriteDeadline.TotalSeconds}-second write deadline";
            context.Log.Note($"The CLOSE {MessageTooBig} and the completion of writes did not finish {missed}; the connection is closed without waiting for them.");
            gaveUpWriting = true;
            await writeCancellation.CancelAsync();

            return false;
        }
    }

    // The next frame's payload, after answering the client frames that arrived when asked to;
    // null when a CLOSE was decided instead.
    private async Task<ReadOnlyMemory<byte>?> ReadNextFramePayloadAsync(
        long offset, int count, Func<long, int, Task<ReadOnlyMemory<byte>?>> readSlice, bool answersClientFramesBetween)
    {
        if (answersClientFramesBetween)
        {
            await AnswerArrivedFramesAsync();
        }

        if (closeFrame is not null)
        {
            return null;
        }

        return count == 0 ? ReadOnlyMemory<byte>.Empty : await readSlice(offset, count);
    }

    // Answers every client frame already read, without waiting for one.
    private async Task AnswerArrivedFramesAsync()
    {
        while (closeFrame is null && pendingRead is { IsCompleted: true } read)
        {
            await AnswerAsync(await read, echoes: false);
        }
    }

    private async Task AnswerAsync(WebSocketFrameReadResult result, bool echoes)
    {
        pendingRead = null;
        if (result.Frame is not { } frame)
        {
            AnswerFrameNotRead(result.Outcome);

            return;
        }

        if (FindHeaderViolation(frame) is { } violation)
        {
            CloseWith(ProtocolError, violation);

            return;
        }

        await AnswerReassemblyStepAsync(reassembler.Accept(frame), echoes);
        if (closeFrame is null)
        {
            StartReading();
        }
    }

    // What the frame reader leaves to the server: every client frame is masked (RFC 6455
    // section 5.1), and no RSV bit is set, since no extension was agreed (section 5.2).
    private static string? FindHeaderViolation(WebSocketFrame frame)
    {
        if (!frame.Masked)
        {
            return "a client frame is not masked";
        }

        return frame.Rsv1 || frame.Rsv2 || frame.Rsv3 ? "a client frame sets a reserved bit" : null;
    }

    private void AnswerFrameNotRead(WebSocketFrameReadOutcome outcome)
    {
        switch (outcome)
        {
            case WebSocketFrameReadOutcome.ConnectionClosed:
                context.Log.Note("The client closed the connection without a CLOSE.");
                break;
            case WebSocketFrameReadOutcome.FrameTooLarge:
                CloseAsTooBig($"a client frame is past --max-message {context.Limits.MaxMessageBytes}");
                break;
            case WebSocketFrameReadOutcome.CloseReasonNotUtf8:
                CloseWith(InvalidPayload, "a client CLOSE's reason is not valid UTF-8");
                break;
            default:
                CloseWith(ProtocolError, ProtocolErrorsInFrames[outcome]);
                break;
        }
    }

    private Task AnswerReassemblyStepAsync(WebSocketReassemblyStep step, bool echoes)
    {
        switch (step.Outcome)
        {
            case WebSocketReassemblyOutcome.FragmentHeld:
                return Task.CompletedTask;
            case WebSocketReassemblyOutcome.MessageComplete:
                return AnswerCompleteMessageAsync(step.Message!, echoes);
            case WebSocketReassemblyOutcome.ControlFrame:
                return AnswerControlFrameAsync(step.ControlFrame!);
            case WebSocketReassemblyOutcome.ContinuationWithoutMessage:
                CloseWith(ProtocolError, "a client continuation frame arrived with no message started");
                break;
            case WebSocketReassemblyOutcome.DataFrameInsideMessage:
                CloseWith(ProtocolError, "a client data frame arrived inside an unfinished message");
                break;
            case WebSocketReassemblyOutcome.MessageTooLarge:
                CloseAsTooBig($"a client message is past --max-message {context.Limits.MaxMessageBytes}");
                break;
            default:
                CloseWith(InvalidPayload, "a client text message is not valid UTF-8");
                break;
        }

        return Task.CompletedTask;
    }

    private async Task EchoAsync(WebSocketMessage message) =>
        await SendMessageAsync(message.Opcode, message.Payload.Length, InMemorySliceReader(message.Payload), answersClientFramesBetween: false);

    private async Task AnswerControlFrameAsync(WebSocketFrame frame)
    {
        if (frame.Opcode == WebSocketOpcode.Ping)
        {
            await AnswerPingAsync(frame.Payload);
        }
        else if (frame.Opcode == WebSocketOpcode.Close)
        {
            AnswerClientClose(frame.Payload);
        }
    }

    private async Task AnswerPingAsync(byte[] payload)
    {
        bool answered;
        await writeGate.WaitAsync(context.CancellationToken);
        try
        {
            answered = await connection.WriteAsync(WebSocketFrameEncoder.EncodeFrame(true, WebSocketOpcode.Pong, payload), context.CancellationToken);
        }
        finally
        {
            writeGate.Release();
        }

        if (answered)
        {
            context.Log.Note($"Answered PING with PONG, {payload.Length} bytes");
        }
    }

    // The frame reader has checked the code and the reason; the answer echoes the code alone.
    private void AnswerClientClose(byte[] payload)
    {
        if (payload.Length == 0)
        {
            context.Log.Note("Client closed with no code");
            closeFrame = EmptyCloseFrame;

            return;
        }

        var code = BinaryPrimitives.ReadUInt16BigEndian(payload);
        context.Log.Note($"Client closed with {code}");
        closeFrame = WebSocketFrameEncoder.EncodeClose(code, "");
    }

    private void CloseWith(ushort code, string why)
    {
        context.Log.Note($"Closing with {code}: {why}");
        closeFrame = WebSocketFrameEncoder.EncodeClose(code, "");
    }

    // The one CLOSE a limit on what the client sends is answered with, its deadline started here,
    // at the violation.
    private void CloseAsTooBig(string why)
    {
        messageTooBigDeadline = new CancellationTokenSource(LimitCloseWriteDeadline, context.TimeProvider);
        CloseWith(MessageTooBig, why);
    }

    private void StartReading() => pendingRead = frameReader.ReadFrameAsync(readCancellation.Token).AsTask();

    private async Task StopReadingAsync()
    {
        await readCancellation.CancelAsync();
        if (pendingRead is { } read)
        {
            await ((Task)read).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    // Decision 5: the CLOSE, if one was decided (none when the client closed without one), the
    // sending side shut down, and a lingering read. No linger follows a write given up on.
    private async Task CloseAsync()
    {
        var closed = !gaveUpWriting && await TryFinishWritingAsync(WriteCloseAndCompleteWritesAsync());
        await StopReadingAsync();
        if (closed)
        {
            await connection.LingerAsync(context.CancellationToken);
        }
    }

    private async Task WriteCloseAndCompleteWritesAsync()
    {
        // Taken before the first await: a write given up on may end after the source is disposed.
        var cancellationToken = writeCancellation.Token;
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            if (closeFrame is { } frame)
            {
                await connection.WriteAsync(frame, cancellationToken);
            }

            serverHalfEnded = true;
            await connection.CompleteWritesAsync(cancellationToken);
        }
        finally
        {
            writeGate.Release();
        }
    }

    // ADR-0071 decision 7 and ADR-0059: CLOSE 1001 within its own one-second deadline, which
    // only shutdown cuts short, then the lingering close on the same terms.
    private async Task SayGoodbyeAtALimitAsync()
    {
        context.Log.Note("Closing with 1001: the exchange reached its idle timeout or maximum duration");
        if (await TryWriteGoingAwayCloseAsync())
        {
            await connection.LingerAsync(context.ShutdownToken);
        }
    }

    private async Task<bool> TryWriteGoingAwayCloseAsync()
    {
        using var deadline = new CancellationTokenSource(LimitCloseWriteDeadline, context.TimeProvider);
        using var deadlineOrShutdown = CancellationTokenSource.CreateLinkedTokenSource(context.ShutdownToken, deadline.Token);
        try
        {
            await connection.WriteAsync(GoingAwayCloseFrame, deadlineOrShutdown.Token);
            await connection.CompleteWritesAsync(deadlineOrShutdown.Token);
        }
        catch (OperationCanceledException) when (!context.ShutdownToken.IsCancellationRequested)
        {
            context.Log.Note($"The CLOSE 1001 was not written within its {LimitCloseWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without it.");

            return false;
        }

        return true;
    }
}
