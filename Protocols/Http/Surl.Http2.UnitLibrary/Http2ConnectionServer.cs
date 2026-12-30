using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Surl.Hpack;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// Serves one HTTP/2 connection whose client preface has been read (RFC 9113; ADR-0081,
/// decisions 5 to 7; ADR-0086, decision 1): reads the client's frames in order, hands each
/// request stream to the <see cref="IHttp2StreamHandler"/> on a task of its own, and ends the connection with
/// <c>GOAWAY</c> when the client breaks a rule or a limit, or the exchange is cancelled.
/// </summary>
/// <remarks>
/// <para>
/// The server's first frame is <c>SETTINGS</c> with <c>MAX_CONCURRENT_STREAMS</c> 100 and
/// <c>MAX_HEADER_LIST_SIZE</c> <c>--max-message</c> (left out when it is 0, no limit). It does not
/// wait for its <c>SETTINGS</c> to be acknowledged; it acknowledges each of the client's, applies
/// <c>HEADER_TABLE_SIZE</c> to its encoder and <c>INITIAL_WINDOW_SIZE</c> to its send windows, and
/// ignores the rest. A <c>PING</c> is answered with an ACK of the same 8 bytes, and <c>PRIORITY</c>
/// and the client's <c>GOAWAY</c> change nothing. The first frame after the preface must be
/// <c>SETTINGS</c>.
/// </para>
/// <para>
/// A request stream opens with a header block, <c>HEADERS</c> and its <c>CONTINUATION</c>s,
/// decoded with one HPACK decoder for the whole connection. A block longer than
/// <c>--max-message</c>, or that decodes to a list past it, ends the connection with
/// <c>ENHANCE_YOUR_CALM</c>, as does one not complete within <c>--head-timeout</c>; one HPACK
/// cannot decode ends it with <c>COMPRESSION_ERROR</c>. A request opening a 101st open stream is
/// reset <c>REFUSED_STREAM</c>, a malformed one (<see cref="Http2RequestHeadMapping"/>), or one
/// whose priority names its own stream, <c>PROTOCOL_ERROR</c>; the connection carries on. A
/// header block on a stream already used is trailers: it ends an open stream's body when it
/// ends the stream and resets the stream <c>PROTOCOL_ERROR</c> otherwise, and is ignored once
/// the stream is closed.
/// </para>
/// <para>
/// <c>DATA</c> is the stream's request body. The connection's receive window is replenished as
/// each <c>DATA</c> arrives, so only a stream's window can be overrun, which ends the connection
/// with <c>FLOW_CONTROL_ERROR</c>; a stream's window is replenished as its handler reads the
/// body. <c>DATA</c> after the client ended its half is reset <c>STREAM_CLOSED</c>, and
/// <c>DATA</c> on a stream that is closed is ignored. After an <c>RST_STREAM</c> in either direction the
/// server writes no more <c>HEADERS</c>, <c>CONTINUATION</c>, <c>DATA</c> or <c>WINDOW_UPDATE</c> on the stream (RFC 9113
/// section 5.1); the connection's own <c>WINDOW_UPDATE</c> still counts the bytes received on it. A handler that returns leaving the client's
/// half open - a refusal, or a body left unread - is followed by <c>RST_STREAM</c> <c>NO_ERROR</c>,
/// unless the exchange was cancelled by then. A <c>PING</c> is answered here; no handler sees it.
/// </para>
/// <para>
/// A handler that throws ends its own stream only (ADR-0198, decision 4): an answer not ended is
/// reset <c>INTERNAL_ERROR</c>, an ended one only <c>NO_ERROR</c> as above, and nothing is sent
/// once the stream was reset or the exchange cancelled. Anything but an <see cref="IOException"/>
/// or the cancellation of a cancelled stream is noted as
/// <c>Exchange &lt;id&gt; reset a stream because the protocol server threw &lt;Type&gt;: &lt;Message&gt; (stream &lt;n&gt;)</c>,
/// or, when no <c>INTERNAL_ERROR</c> follows, as
/// <c>Exchange &lt;id&gt; sent no INTERNAL_ERROR although the protocol server threw ...</c>.
/// </para>
/// <para>
/// When the client closes, the open streams finish what their windows let them send. When the
/// exchange is cancelled - a limit or shutdown (ADR-0059) - the streams are cut off; a handler
/// that catches it may end its stream once more with <see cref="Http2RequestStream.WriteFarewellTrailersAsync"/>
/// or <see cref="Http2RequestStream.WriteFarewellResetAsync"/>, which every handler finishes before
/// the connection's own farewell (ADR-0116, amendment 1). Then
/// <c>GOAWAY</c> naming the highest stream received, <c>NO_ERROR</c>, is written within
/// <see cref="FarewellWriteDeadline"/>; the cancellation then escapes at shutdown and not for a
/// limit.
/// </para>
/// <para>
/// When the connection fails with an <see cref="IOException"/>, reading or writing, the streams are
/// cut off as a cancellation cuts them off, each request body still arriving ended early; every
/// handler is awaited, nothing more is written by the server, and the exception then escapes.
/// </para>
/// <para>
/// A connection error that is a limit of ADR-0081 decision 5 - the head timeout on a header
/// block, a header block or list past <c>--max-message</c>, a frame past 16384 bytes, <c>DATA</c>
/// past a stream's window - has <see cref="FarewellWriteDeadline"/> from the violation for the
/// whole close (ADR-0006, section 5 and amendment 3): the streams' answers ending, the bytes
/// queued ahead, the <c>GOAWAY</c> and the completion of writes. Past it the server stops waiting,
/// notes that in the exchange log, cuts the streams' writes off and returns without aborting
/// the connection.
/// </para>
/// <para>
/// A handler's limit refusal given up on at its own write deadline
/// (<see cref="Http2RequestStream.TryWriteLimitRefusalAsync"/>) abandons the connection: every
/// stream is cut off, nothing more is written, no <c>GOAWAY</c> either, and the server returns
/// without completing writes or aborting the connection (ADR-0006, amendment 7). A connection
/// error already found, whose <c>GOAWAY</c> was still to be written, is noted as not sent.
/// </para>
/// <para>
/// The exchange log gives the reason of every connection error, a limit's included, with what
/// became of its <c>GOAWAY</c>: answered, cut off by the exchange's cancellation (the farewell's
/// own note follows), failed with the connection, past a limit's deadline, or not sent on a
/// connection given up.
/// </para>
/// </remarks>
public sealed class Http2ConnectionServer
{
    /// <summary>The most streams a client may have open at once (ADR-0081, decision 5).</summary>
    public const int MaxConcurrentStreams = 100;

    /// <summary>
    /// How long the farewell <c>GOAWAY</c> of a cancelled exchange may take to write
    /// (ADR-0006, section 5; ADR-0059, decision 3), and how long the whole close of a
    /// connection ended for a limit may take.
    /// </summary>
    public static readonly TimeSpan FarewellWriteDeadline = TimeSpan.FromSeconds(1);

    private readonly IHttp2StreamHandler handler;
    private readonly Dictionary<string, IHttp2ExtendedConnectHandler> extendedConnectHandlers;
    private readonly ExchangeContext context;
    private readonly IConnection connection;
    private readonly Http2FrameReader reader;
    private readonly Http2FrameWriter frames;
    private readonly Http2SendWindows windows = new();
    private readonly HpackDecoder decoder;
    private readonly ConcurrentDictionary<int, Http2Stream> streams = new();
    private readonly List<Task> answering = [];

    // Ends the connection's reads and writes: the exchange's cancellation, or its abandonment.
    private readonly CancellationTokenSource connectionEnd;

    // Cuts the streams' writes off: the connection's end, or a limit close's deadline.
    private readonly CancellationTokenSource streamWrites;
    private readonly MemoryStream headerBlock = new();
    private Http2HeadersFrame? headerBlockStart;
    private CancellationTokenSource? headerBlockTimeout;
    private bool headerBlockOpensStream;
    private int lastStreamId;
    private bool hasReadClientSettings;
    private bool isAbandoned;
    private bool isEndedByServer;

    /// <summary>
    /// Creates a server for one connection whose client preface has been read.
    /// </summary>
    /// <param name="handler">Serves every request stream that passed validation.</param>
    /// <param name="context">The exchange: its clock, limits, log and cancellation.</param>
    /// <param name="connection">The connection, positioned just after the client preface.</param>
    /// <param name="extendedConnectHandlers">The handlers of extended <c>CONNECT</c> (RFC 8441), each for its own <c>:protocol</c>; with any, the server's <c>SETTINGS</c> carry <c>SETTINGS_ENABLE_CONNECT_PROTOCOL</c> 1, and without, a <c>:protocol</c> is malformed as before (ADR-0227).</param>
    /// <exception cref="ArgumentException">Two handlers name one <c>:protocol</c>.</exception>
    public Http2ConnectionServer(IHttp2StreamHandler handler, ExchangeContext context, IConnection connection, IReadOnlyCollection<IHttp2ExtendedConnectHandler>? extendedConnectHandlers = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(connection);
        this.handler = handler;
        this.extendedConnectHandlers = (extendedConnectHandlers ?? []).ToDictionary(extended => extended.Protocol, StringComparer.Ordinal);
        this.context = context;
        this.connection = connection;
        connectionEnd = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        streamWrites = CancellationTokenSource.CreateLinkedTokenSource(connectionEnd.Token);
        reader = new Http2FrameReader(connection, Http2FrameReader.DefaultMaxFrameSize);
        frames = new Http2FrameWriter(connection);
        decoder = new HpackDecoder(HpackDecoder.DefaultMaximumTableSize, (int)Math.Min(NoLimitAsMax(context.Limits.MaxMessageBytes), int.MaxValue));
    }

    private CancellationToken ConnectionToken => connectionEnd.Token;

    /// <summary>
    /// Serves the connection until the client closes it, a connection error ends it, a limit's
    /// refusal on a stream is given up on, or the exchange is cancelled.
    /// </summary>
    /// <returns>A task that completes when the exchange is over.</returns>
    /// <exception cref="OperationCanceledException">The exchange was cancelled at shutdown.</exception>
    /// <exception cref="IOException">The connection failed; every stream handler has ended.</exception>
    public Task ServeAsync() => ServeAsync(ReadFramesAsync);

    /// <summary>
    /// Serves a connection upgraded from HTTP/1.1 with <c>Upgrade: h2c</c> once its <c>101</c> is
    /// written (RFC 7540 section 3.2; ADR-0091): the server's <c>SETTINGS</c> goes out at once,
    /// <paramref name="clientSettings"/> are applied as the client's first <c>SETTINGS</c>, which
    /// the <c>101</c> acknowledged, and once the client's preface has been read
    /// <paramref name="upgradedRequest"/> is answered on stream 1, half-closed by the client.
    /// Bytes other than the preface end the connection with <c>GOAWAY</c> <c>PROTOCOL_ERROR</c>,
    /// last stream 0. After that it is served as <see cref="ServeAsync()"/> serves.
    /// </summary>
    /// <param name="upgradedRequest">The head of the HTTP/1.1 request that asked for the upgrade, which has no body.</param>
    /// <param name="clientSettings">The settings its <c>HTTP2-Settings</c> field carried (<see cref="Http2SettingsPayload"/>).</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    /// <exception cref="OperationCanceledException">The exchange was cancelled at shutdown.</exception>
    /// <exception cref="IOException">The connection failed; every stream handler has ended.</exception>
    public Task ServeUpgradedAsync(Http2RequestHead upgradedRequest, IReadOnlyList<Http2Setting> clientSettings) =>
        ServeAsync(() => ServeUpgradedStreamThenReadFramesAsync(upgradedRequest, clientSettings));

    private async Task ServeAsync(Func<Task<Http2ConnectionError?>> readFramesAsync)
    {
        // A cancellation or a failure of the connection, either of which cuts the streams off.
        ExceptionDispatchInfo? interruption = null;
        try
        {
            await frames.WriteAsync(ServerSettings(), ConnectionToken);
            await EndAsync(await readFramesAsync());
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException)
        {
            interruption = ExceptionDispatchInfo.Capture(exception);
        }
        finally
        {
            headerBlockTimeout?.Dispose();
        }

        if (interruption is null)
        {
            return;
        }

        if (interruption.SourceException is IOException)
        {
            await CutOffStreamsAsync();
        }
        else if (await EndCancelledExchangeAsync())
        {
            return;
        }

        interruption.Throw();
    }

    // True when the cancellation goes no further: the connection was abandoned, or a limit
    // cancelled the exchange. At shutdown it escapes, after the farewell.
    private async Task<bool> EndCancelledExchangeAsync()
    {
        await Task.WhenAll(answering);
        if (isAbandoned)
        {
            return true;
        }

        await WriteFarewellAsync();

        return context.IsCancelledForALimit;
    }

    // The connection failed: every stream is ended as a cancellation ends it, and its handler
    // awaited, so none is left waiting on a connection that can bring it nothing more.
    private async Task CutOffStreamsAsync()
    {
        foreach (var stream in streams.Values)
        {
            stream.Reset();
        }

        await connectionEnd.CancelAsync();
        await Task.WhenAll(answering);
    }

    private static long NoLimitAsMax(long limit) => limit == 0 ? long.MaxValue : limit;

    private Http2SettingsFrame ServerSettings()
    {
        var limits = context.Limits;
        List<Http2Setting> settings = [new(Http2SettingIdentifier.MaxConcurrentStreams, MaxConcurrentStreams)];
        if (limits.MaxMessageBytes != 0)
        {
            settings.Add(new(Http2SettingIdentifier.MaxHeaderListSize, (uint)Math.Min(limits.MaxMessageBytes, uint.MaxValue)));
        }

        if (extendedConnectHandlers.Count > 0)
        {
            // RFC 8441 section 3: sent once, in the first SETTINGS, so it is never lowered.
            settings.Add(new(Http2SettingIdentifier.EnableConnectProtocol, 1));
        }

        return new Http2SettingsFrame(false, settings);
    }

    // The upgraded request is stream 1 (RFC 7540 section 3.2), opened only once the client's
    // preface is read, so the client sees its answer after it has spoken HTTP/2 itself, as
    // measured. The preface is read exactly, leaving its first frames to the frame reader.
    private async Task<Http2ConnectionError?> ServeUpgradedStreamThenReadFramesAsync(Http2RequestHead upgradedRequest, IReadOnlyList<Http2Setting> clientSettings)
    {
        // No stream is open yet, so INITIAL_WINDOW_SIZE cannot overflow one: this never fails.
        _ = await ApplySettingsAsync(clientSettings);
        var preface = new Http2ConnectionPreface(Http2ConnectionPreface.Preface.Length);
        await preface.ReadAsync(connection, ConnectionToken);
        if (!preface.IsComplete)
        {
            return new(Http2ErrorCode.ProtocolError, $"after the 101 the client sent {preface.BytesRead.Length} bytes that are not the HTTP/2 connection preface");
        }

        lastStreamId = 1;
        OpenStream(new Http2HeadersFrame(1, [], EndStream: true, EndHeaders: true, null), upgradedRequest);

        return await ReadFramesAsync();
    }

    // Null when the client closed; otherwise the connection error that ends the connection.
    private async Task<Http2ConnectionError?> ReadFramesAsync()
    {
        while (true)
        {
            var result = await ReadNextFrameAsync();
            if (result is null)
            {
                return Limit(Http2ErrorCode.EnhanceYourCalm, $"the header block of stream {headerBlockStart!.StreamId} was not complete within the head timeout");
            }

            if (result.Outcome is Http2FrameReadOutcome.ConnectionClosed or Http2FrameReadOutcome.ConnectionClosedMidFrame)
            {
                context.Log.Note($"The client closed the HTTP/2 connection: {result.Outcome}.");

                return null;
            }

            var error = await AcceptAsync(result);
            if (error is not null)
            {
                return error;
            }
        }
    }

    // Null when the head timeout ran out part way through a header block.
    private async Task<Http2FrameReadResult?> ReadNextFrameAsync()
    {
        if (headerBlockTimeout is null)
        {
            return await reader.ReadFrameAsync(ConnectionToken);
        }

        using var timeoutOrExchange = CancellationTokenSource.CreateLinkedTokenSource(ConnectionToken, headerBlockTimeout.Token);
        try
        {
            return await reader.ReadFrameAsync(timeoutOrExchange.Token);
        }
        catch (OperationCanceledException) when (!ConnectionToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private Task<Http2ConnectionError?> AcceptAsync(Http2FrameReadResult result)
    {
        if (OrderError(result.Frame) is { } error)
        {
            return Task.FromResult<Http2ConnectionError?>(error);
        }

        return result.Outcome switch
        {
            Http2FrameReadOutcome.FrameRead => AcceptFrameAsync(result.Frame!),
            Http2FrameReadOutcome.Malformed => AcceptMalformedAsync(result.Header!.Value, result.Malformation!.Value),
            _ => Task.FromResult<Http2ConnectionError?>(null),
        };
    }

    // The first frame must be the client's SETTINGS (RFC 9113 section 3.4), and nothing but the
    // CONTINUATIONs of a header block may come between its HEADERS and END_HEADERS (section 6.10).
    private Http2ConnectionError? OrderError(Http2Frame? frame)
    {
        if (!hasReadClientSettings)
        {
            hasReadClientSettings = true;
            if (frame is not Http2SettingsFrame { Ack: false })
            {
                return new(Http2ErrorCode.ProtocolError, "the client preface did not go on with a SETTINGS frame");
            }
        }

        return headerBlockStart is { } start && !ContinuesHeaderBlock(frame, start.StreamId)
            ? new(Http2ErrorCode.ProtocolError, $"a frame other than CONTINUATION interrupted the header block of stream {start.StreamId}")
            : null;
    }

    private static bool ContinuesHeaderBlock(Http2Frame? frame, int streamId) =>
        frame is Http2ContinuationFrame continuation && continuation.StreamId == streamId;

    private async Task<Http2ConnectionError?> AcceptMalformedAsync(Http2FrameHeader header, Http2FrameMalformation malformation)
    {
        var code = Http2FrameMalformations.ErrorCodeOf(malformation);
        if (Http2FrameMalformations.IsConnectionError(malformation))
        {
            return new(code, $"a frame of type {header.Type} on stream {header.StreamId} was malformed: {malformation}", IsLimit: malformation == Http2FrameMalformation.FrameTooLarge);
        }

        await ResetStreamAsync(header.StreamId, code, $"a frame of type {header.Type} was malformed: {malformation}");

        return null;
    }

    private Task<Http2ConnectionError?> AcceptFrameAsync(Http2Frame frame) => frame.StreamId == 0
        ? AcceptConnectionFrameAsync(frame)
        : AcceptStreamFrameAsync(frame);

    private Task<Http2ConnectionError?> AcceptConnectionFrameAsync(Http2Frame frame) => frame switch
    {
        Http2SettingsFrame settings => AcceptSettingsAsync(settings),
        Http2PingFrame ping => AcceptPingAsync(ping),
        Http2WindowUpdateFrame update => Task.FromResult(windows.GrowConnectionWindow(update.Increment)
            ? null
            : new Http2ConnectionError(Http2ErrorCode.FlowControlError, "a WINDOW_UPDATE grew the connection's send window past 2^31-1")),
        _ => Task.FromResult(AcceptGoAway((Http2GoAwayFrame)frame)),
    };

    private Task<Http2ConnectionError?> AcceptStreamFrameAsync(Http2Frame frame) => frame switch
    {
        Http2HeadersFrame headers => AcceptHeadersAsync(headers),
        Http2ContinuationFrame continuation => AcceptContinuationAsync(continuation),
        Http2DataFrame data => AcceptDataAsync(data),
        _ => AcceptStreamControlFrameAsync(frame),
    };

    private Task<Http2ConnectionError?> AcceptStreamControlFrameAsync(Http2Frame frame) => frame switch
    {
        Http2WindowUpdateFrame update => AcceptStreamWindowUpdateAsync(update),
        Http2RstStreamFrame reset => Task.FromResult(AcceptRstStream(reset)),
        Http2PushPromiseFrame => Task.FromResult<Http2ConnectionError?>(new(Http2ErrorCode.ProtocolError, "the client sent PUSH_PROMISE")),
        _ => Task.FromResult<Http2ConnectionError?>(null),
    };

    private async Task<Http2ConnectionError?> AcceptSettingsAsync(Http2SettingsFrame settings)
    {
        if (settings.Ack)
        {
            return null;
        }

        if (await ApplySettingsAsync(settings.Settings) is { } error)
        {
            return error;
        }

        await frames.WriteAsync(Http2SettingsFrame.Acknowledgement, ConnectionToken);

        return null;
    }

    private async Task<Http2ConnectionError?> ApplySettingsAsync(IReadOnlyList<Http2Setting> settings)
    {
        foreach (var setting in settings)
        {
            if (setting.Identifier == Http2SettingIdentifier.HeaderTableSize)
            {
                await frames.SetClientHeaderTableSizeAsync(setting.Value, ConnectionToken);
            }
            else if (setting.Identifier == Http2SettingIdentifier.InitialWindowSize && !windows.ChangeInitialStreamWindow(setting.Value))
            {
                return new(Http2ErrorCode.FlowControlError, "a SETTINGS_INITIAL_WINDOW_SIZE grew a stream's send window past 2^31-1");
            }
        }

        return null;
    }

    private async Task<Http2ConnectionError?> AcceptPingAsync(Http2PingFrame ping)
    {
        if (!ping.Ack)
        {
            await frames.WriteAsync(ping with { Ack = true }, ConnectionToken);
        }

        return null;
    }

    private Http2ConnectionError? AcceptGoAway(Http2GoAwayFrame goAway)
    {
        context.Log.Note($"The client sent GOAWAY {goAway.ErrorCode}, last stream {goAway.LastStreamId}.");

        return null;
    }

    private Http2ConnectionError? AcceptRstStream(Http2RstStreamFrame reset)
    {
        if (reset.StreamId > lastStreamId)
        {
            return new(Http2ErrorCode.ProtocolError, $"RST_STREAM on stream {reset.StreamId}, which was never opened");
        }

        if (streams.TryGetValue(reset.StreamId, out var stream))
        {
            context.Log.Note($"The client reset stream {reset.StreamId} with {reset.ErrorCode}.");
            stream.CloseByRstStream();
        }

        return null;
    }

    private async Task<Http2ConnectionError?> AcceptStreamWindowUpdateAsync(Http2WindowUpdateFrame update)
    {
        if (update.StreamId > lastStreamId)
        {
            return new(Http2ErrorCode.ProtocolError, $"WINDOW_UPDATE on stream {update.StreamId}, which was never opened");
        }

        if (!windows.GrowStreamWindow(update.StreamId, update.Increment))
        {
            await ResetStreamAsync(update.StreamId, Http2ErrorCode.FlowControlError, "a WINDOW_UPDATE grew the stream's send window past 2^31-1");
        }

        return null;
    }

    private async Task<Http2ConnectionError?> AcceptHeadersAsync(Http2HeadersFrame headers)
    {
        if (headers.StreamId % 2 == 0)
        {
            return new(Http2ErrorCode.ProtocolError, $"HEADERS on stream {headers.StreamId}: a client opens odd-numbered streams");
        }

        headerBlockOpensStream = headers.StreamId > lastStreamId;
        lastStreamId = Math.Max(lastStreamId, headers.StreamId);
        headerBlockStart = headers;
        headerBlockTimeout = new CancellationTokenSource(Http2HeadTimeoutDelay.For(context.Limits.HeadTimeout), context.TimeProvider);

        return await AppendToHeaderBlockAsync(headers.FieldBlockFragment, headers.EndHeaders);
    }

    private async Task<Http2ConnectionError?> AcceptContinuationAsync(Http2ContinuationFrame continuation) =>
        headerBlockStart is null
            ? new(Http2ErrorCode.ProtocolError, $"CONTINUATION on stream {continuation.StreamId} with no header block to continue")
            : await AppendToHeaderBlockAsync(continuation.FieldBlockFragment, continuation.EndHeaders);

    private async Task<Http2ConnectionError?> AppendToHeaderBlockAsync(byte[] fragment, bool endHeaders)
    {
        headerBlock.Write(fragment);
        if (headerBlock.Length > NoLimitAsMax(context.Limits.MaxMessageBytes))
        {
            return Limit(Http2ErrorCode.EnhanceYourCalm, $"the header block of stream {headerBlockStart!.StreamId} is longer than the {context.Limits.MaxMessageBytes}-byte message limit");
        }

        return endHeaders ? await CompleteHeaderBlockAsync() : null;
    }

    private async Task<Http2ConnectionError?> CompleteHeaderBlockAsync()
    {
        var start = headerBlockStart!;
        var decoded = decoder.Decode(headerBlock.ToArray());
        headerBlock.SetLength(0);
        headerBlockStart = null;
        headerBlockTimeout!.Dispose();
        headerBlockTimeout = null;
        if (!decoded.IsDecoded)
        {
            return decoded.Error == HpackDecodingError.HeaderListTooLarge
                ? Limit(Http2ErrorCode.EnhanceYourCalm, $"the header list of stream {start.StreamId} is larger than the {context.Limits.MaxMessageBytes}-byte message limit")
                : new(Http2ErrorCode.CompressionError, $"the header block of stream {start.StreamId} could not be decoded: {decoded.Error}");
        }

        await (headerBlockOpensStream ? AcceptRequestAsync(start, decoded.Fields) : AcceptTrailersAsync(start));

        return null;
    }

    private async Task AcceptTrailersAsync(Http2HeadersFrame start)
    {
        if (!streams.TryGetValue(start.StreamId, out var stream))
        {
            context.Log.Note($"A header block on stream {start.StreamId}, which is closed, was ignored.");

            return;
        }

        if (!start.EndStream || !stream.Body.IsStillArriving)
        {
            await ResetStreamAsync(start.StreamId, Http2ErrorCode.ProtocolError, "trailers that do not end the stream, or after the stream's END_STREAM");

            return;
        }

        stream.Body.End();
    }

    private async Task AcceptRequestAsync(Http2HeadersFrame start, IReadOnlyList<HpackHeaderField> fields)
    {
        var (head, malformation) = Http2RequestHeadMapping.Map(fields, allowsExtendedConnect: extendedConnectHandlers.Count > 0);
        if (start.Priority?.StreamDependency == start.StreamId)
        {
            await ResetStreamAsync(start.StreamId, Http2ErrorCode.ProtocolError, "its priority names the stream itself");
        }
        else if (streams.Count >= MaxConcurrentStreams)
        {
            await ResetStreamAsync(start.StreamId, Http2ErrorCode.RefusedStream, $"it would be past the {MaxConcurrentStreams}-stream limit");
        }
        else if (head is null)
        {
            await ResetStreamAsync(start.StreamId, Http2ErrorCode.ProtocolError, $"the request is malformed: {malformation}");
        }
        else
        {
            OpenStream(start, head);
        }
    }

    private void OpenStream(Http2HeadersFrame start, Http2RequestHead head)
    {
        var streamId = start.StreamId;
        Http2Stream? stream = null;
        var body = new Http2RequestBody(!start.EndStream, head.ContentLength, increment => ReplenishStreamAsync(stream!, increment));
        stream = new Http2Stream(streamId, body, ConnectionToken);
        streams[streamId] = stream;
        windows.OpenStream(streamId);
        answering.RemoveAll(task => task.IsCompletedSuccessfully);
        var opened = stream;
        var requestStream = new Http2RequestStream(
            stream,
            head,
            frames,
            windows,
            (code, reason) => ResetStreamAsync(streamId, code, reason),
            () => ResetUnendedRequestAsync(opened),
            AbandonAsync,
            () => isEndedByServer,
            streamWrites.Token,
            context.CancellationToken,
            context.TimeProvider);
        answering.Add(ServeStreamAsync(stream, requestStream));
    }

    private async Task ServeStreamAsync(Http2Stream stream, Http2RequestStream requestStream)
    {
        try
        {
            await ServeRequestAsync(requestStream, stream.Token);

            // A cancelled exchange gets no such reset: only a farewell comes before the GOAWAY.
            // The exchange's token is asked, because a handler the cancellation woke may be done
            // before the cancellation has reached the streams' writes.
            if (!context.CancellationToken.IsCancellationRequested)
            {
                await ResetUnendedRequestAsync(stream);
            }
        }
        catch (OperationCanceledException) when (stream.Token.IsCancellationRequested || stream.IsClosedByRstStream)
        {
            // The client reset the stream, or the connection is ending; either is noted where it happens.
        }
        catch (IOException failure)
        {
            context.Log.Note($"Stream {stream.Id} ended before its answer was sent: {failure.Message}");
            await EndFailedStreamAsync(stream);
        }
        catch (Exception thrown)
        {
            context.Log.Note(ThrownNote(stream, thrown));
            await EndFailedStreamAsync(stream);
        }
        finally
        {
            streams.TryRemove(stream.Id, out _);
            frames.ForgetStream(stream.Id);
            windows.CloseStream(stream.Id);
            stream.Dispose();
        }
    }

    // An extended CONNECT goes to the handler of its :protocol, and to a 501 when none names it (RFC 9220 section 3, ADR-0227 decision 2).
    private Task ServeRequestAsync(Http2RequestStream requestStream, CancellationToken cancellationToken)
    {
        if (requestStream.Head.Protocol is not { } protocol)
        {
            return handler.ServeStreamAsync(requestStream, cancellationToken);
        }

        return extendedConnectHandlers.TryGetValue(protocol, out var extended)
            ? extended.ServeSessionAsync(new Http2ExtendedConnectSession(requestStream), cancellationToken)
            : requestStream.WriteHeadersAsync([new(":status", "501"), new("content-length", "0")], endStream: true);
    }

    // Whether a reset may still follow a failed handler: not once the stream was reset, by either
    // side or by the connection's end, nor once the exchange was cancelled.
    private bool CanStillBeReset(Http2Stream stream) =>
        !context.CancellationToken.IsCancellationRequested && !stream.Token.IsCancellationRequested;

    // ADR-0198, decision 4 and amendment 1: the note of a handler that threw, which says whether
    // RST_STREAM INTERNAL_ERROR follows.
    private string ThrownNote(Http2Stream stream, Exception thrown)
    {
        var did = CanStillBeReset(stream) && !frames.HasEndedAnswer(stream.Id)
            ? "reset a stream because"
            : "sent no INTERNAL_ERROR although";

        return $"Exchange {context.ExchangeId} {did} the protocol server threw {thrown.GetType().Name}: {thrown.Message} (stream {stream.Id})";
    }

    // The stream of a handler that failed is never left unanswered (ADR-0198, decision 4): an
    // answer not ended is reset INTERNAL_ERROR (RFC 9113 section 5.4.2), and an ended one is
    // followed by what follows any handler's.
    private async Task EndFailedStreamAsync(Http2Stream stream)
    {
        if (!CanStillBeReset(stream))
        {
            return;
        }

        try
        {
            await (frames.HasEndedAnswer(stream.Id) ? ResetUnendedRequestAsync(stream) : ResetFailedAnswerAsync(stream));
        }
        catch (Exception failure) when (failure is IOException or OperationCanceledException)
        {
            // The connection failed or ended under the reset: there is no client left to tell.
        }
    }

    private async Task ResetFailedAnswerAsync(Http2Stream stream)
    {
        stream.CloseByRstStream();
        await frames.WriteAsync(new Http2RstStreamFrame(stream.Id, Http2ErrorCode.InternalError), streamWrites.Token);
    }

    // An answered stream whose client's half is still open is reset NO_ERROR (RFC 9113 section
    // 8.1), once: a limit's refusal sends it within its write deadline, ahead of the handler's return.
    private async Task ResetUnendedRequestAsync(Http2Stream stream)
    {
        // Nothing follows an abandonment, even from a second refusal given up on while the first
        // one's cancellation has not yet reached the streams' writes.
        if (!isAbandoned && stream.Body.IsStillArriving && !stream.IsUnendedRequestReset)
        {
            stream.IsUnendedRequestReset = true;
            await frames.WriteAsync(new Http2RstStreamFrame(stream.Id, Http2ErrorCode.NoError), streamWrites.Token);
        }
    }

    // A stream's limit refusal missed its write deadline (ADR-0006, amendment 7): the read loop and
    // every write are cut off, and nothing more is written.
    private Task AbandonAsync()
    {
        isAbandoned = true;
        isEndedByServer = true;

        return connectionEnd.CancelAsync();
    }

    private async Task<Http2ConnectionError?> AcceptDataAsync(Http2DataFrame data)
    {
        if (data.StreamId > lastStreamId)
        {
            return new(Http2ErrorCode.ProtocolError, $"DATA on stream {data.StreamId}, which was never opened");
        }

        var connectionReplenishment = data.PayloadLength > 0 ? new Http2WindowUpdateFrame(0, data.PayloadLength) : null;
        if (!TakeFromArrivingStreamWindow(data))
        {
            // The violation: the connection's WINDOW_UPDATE goes out inside the limit's deadline.
            return Limit(Http2ErrorCode.FlowControlError, $"DATA on stream {data.StreamId} went past the window the server granted", connectionReplenishment);
        }

        if (connectionReplenishment is not null)
        {
            await frames.WriteAsync(connectionReplenishment, ConnectionToken);
        }

        return streams.TryGetValue(data.StreamId, out var stream) ? await AcceptStreamDataAsync(stream, data) : null;
    }

    // Takes the DATA from the window of its stream, when that stream's body is still arriving;
    // false when the frame is past the window the server granted.
    private bool TakeFromArrivingStreamWindow(Http2DataFrame data) =>
        !streams.TryGetValue(data.StreamId, out var stream)
        || !stream.Body.IsStillArriving
        || stream.TakeFromReceiveWindow(data.PayloadLength);

    private async Task<Http2ConnectionError?> AcceptStreamDataAsync(Http2Stream stream, Http2DataFrame data)
    {
        if (!stream.Body.IsStillArriving)
        {
            await ResetStreamAsync(stream.Id, Http2ErrorCode.StreamClosed, "DATA after the stream's END_STREAM");

            return null;
        }

        var padding = data.PayloadLength - data.Data.Length;
        if (padding > 0)
        {
            await ReplenishStreamAsync(stream, padding);
        }

        if (data.Data.Length > 0)
        {
            stream.Body.Receive(data.Data);
        }

        if (data.EndStream)
        {
            stream.Body.End();
        }

        return null;
    }

    private async Task ReplenishStreamAsync(Http2Stream stream, int increment)
    {
        stream.GiveBackToReceiveWindow(increment);
        await frames.TryWriteStreamFrameAsync(new Http2WindowUpdateFrame(stream.Id, increment), () => stream.IsClosedByRstStream, streamWrites.Token);
    }

    private async Task ResetStreamAsync(int streamId, Http2ErrorCode code, string reason)
    {
        context.Log.Note($"Stream {streamId} was reset with {code}: {reason}.");
        if (streams.TryGetValue(streamId, out var stream))
        {
            stream.CloseByRstStream();
        }

        await frames.WriteAsync(new Http2RstStreamFrame(streamId, code), streamWrites.Token);
    }

    private static Http2ConnectionError Limit(Http2ErrorCode code, string reason, Http2Frame? frameAhead = null) =>
        new(code, reason, IsLimit: true, frameAhead);

    private static string AnsweredNote(Http2ConnectionError error) => $"{error.Reason}; answered GOAWAY {error.Code} and closed.";

    private static string FailedNote(Http2ConnectionError error) => $"{error.Reason}; the connection failed before it was closed with GOAWAY {error.Code}.";

    private static string CancelledNote(Http2ConnectionError error) => $"{error.Reason}; the exchange was cancelled before it was closed with GOAWAY {error.Code}.";

    private static string AbandonedNote(Http2ConnectionError error) => $"{error.Reason}; a limit's refusal missed its write deadline and the connection was given up, so no GOAWAY {error.Code} was sent.";

    // The client closed: the open streams finish what their windows let them send. A
    // connection error: they are cut off, and GOAWAY names the highest stream received.
    private async Task EndAsync(Http2ConnectionError? error)
    {
        windows.StopUpdates();
        isEndedByServer |= error is not null;
        foreach (var stream in streams.Values)
        {
            if (error is null)
            {
                stream.Body.Abandon();
            }
            else
            {
                stream.Reset();
            }
        }

        await (error is { IsLimit: true } ? CloseForLimitAsync(error) : CloseAsync(error));
    }

    // The client closed, or broke a rule that is no limit.
    private async Task CloseAsync(Http2ConnectionError? error)
    {
        await Task.WhenAll(answering);

        // An abandoned connection is not completed either: its completion of writes may take no token.
        if (isAbandoned)
        {
            NoteNoGoAwayOnTheAbandonedConnection(error);
            return;
        }

        if (error is not null)
        {
            await AnswerConnectionErrorAsync(error);
            return;
        }

        await connection.CompleteWritesAsync(ConnectionToken);
    }

    // A connection error found on a connection a refusal then gave up is still noted: it is why
    // the client gets no more, and no GOAWAY names it.
    private void NoteNoGoAwayOnTheAbandonedConnection(Http2ConnectionError? error)
    {
        if (error is not null)
        {
            context.Log.Note(AbandonedNote(error));
        }
    }

    // The log gives the reason whether or not the GOAWAY gets out, and says it was answered only once it has.
    private async Task AnswerConnectionErrorAsync(Http2ConnectionError error)
    {
        try
        {
            await frames.WriteAsync(new Http2GoAwayFrame(lastStreamId, error.Code, []), ConnectionToken);
            await connection.CompleteWritesAsync(ConnectionToken);
            context.Log.Note(AnsweredNote(error));
        }
        catch (OperationCanceledException)
        {
            context.Log.Note(CancelledNote(error));
            throw;
        }
        catch (IOException)
        {
            context.Log.Note(FailedNote(error));
            throw;
        }
    }

    // The whole close within one deadline from the violation (ADR-0006, section 5 and
    // amendment 3). The wait is cut off too: a TLS close_notify takes no token. A cancelled
    // exchange escapes to the farewell instead, and an abandoned connection to nothing, each
    // after the log has the limit and that its close was cut off.
    private async Task CloseForLimitAsync(Http2ConnectionError limit)
    {
        using var deadline = new CancellationTokenSource(FarewellWriteDeadline, context.TimeProvider);
        using var deadlineOrExchange = CancellationTokenSource.CreateLinkedTokenSource(ConnectionToken, deadline.Token);
        try
        {
            await WriteLimitCloseAsync(limit, deadlineOrExchange.Token).WaitAsync(deadlineOrExchange.Token);
            context.Log.Note(AnsweredNote(limit));
        }
        catch (OperationCanceledException) when (!ConnectionToken.IsCancellationRequested)
        {
            context.Log.Note($"{limit.Reason}; GOAWAY {limit.Code} and the completion of writes did not finish within their {FarewellWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without waiting for them.");
            await streamWrites.CancelAsync();
        }
        catch (OperationCanceledException)
        {
            context.Log.Note(isAbandoned ? AbandonedNote(limit) : CancelledNote(limit));
            throw;
        }
        catch (IOException)
        {
            context.Log.Note(FailedNote(limit));
            throw;
        }
    }

    private async Task WriteLimitCloseAsync(Http2ConnectionError limit, CancellationToken cancellationToken)
    {
        await Task.WhenAll(answering);
        if (limit.FrameAhead is { } frameAhead)
        {
            await frames.WriteAsync(frameAhead, cancellationToken);
        }

        await frames.WriteAsync(new Http2GoAwayFrame(lastStreamId, limit.Code, []), cancellationToken);
        await connection.CompleteWritesAsync(cancellationToken);
    }

    // The exchange was cancelled (ADR-0059): GOAWAY NO_ERROR within its own deadline, which a
    // cancelled exchange token cannot give.
    private async Task WriteFarewellAsync()
    {
        using var deadline = new CancellationTokenSource(FarewellWriteDeadline, context.TimeProvider);
        try
        {
            await frames.WriteAsync(new Http2GoAwayFrame(lastStreamId, Http2ErrorCode.NoError, []), deadline.Token);
            await connection.CompleteWritesAsync(deadline.Token);
            context.Log.Note($"The exchange was cancelled; answered GOAWAY NoError, last stream {lastStreamId}, and closed.");
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            context.Log.Note($"The farewell GOAWAY was not written within its {FarewellWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without it.");
        }
    }
}
