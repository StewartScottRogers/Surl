using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// Drives <see cref="Http3ConnectionServer"/> with a handler of the test's own, over the in-memory
/// QUIC test connection (<see cref="Http3TestQuicClient"/>): pinned upstream curl's recorded
/// Initials, then HTTP/3 frames written from RFC 9114 and RFC 9204. No HTTP server is involved.
/// </summary>
[TestClass]
public sealed class Http3ConnectionServerTests
{
    private const ulong H3NoError = 0x100;
    private const ulong H3InternalError = 0x102;
    private const ulong H3MessageError = 0x10e;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ServeAsync_RequestStream_IsHandedToTheHandlerWhichAnswersItWithNoHttpServer()
    {
        using var client = new Http3TestQuicClient();
        Http3RequestHead? head = null;
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            head = stream.Head;
            var body = await ReadBodyAsync(stream, token);
            await stream.WriteHeadersAsync([new(":status", "200"), new("content-type", "text/plain")], endStream: false, token);
            await stream.WriteDataAsync(Encoding.ASCII.GetBytes("echo " + body), endStream: true, token);
        });
        await StartAsync(client, handler);

        client.Send(0, [.. client.Request("POST", "/echo", ("content-length", "5")), .. Http3TestQuicClient.Frame(Http3FrameType.Data, Encoding.ASCII.GetBytes("hello"))], fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        var response = client.Response(0);
        Assert.AreEqual("POST", head!.Method);
        Assert.AreEqual("/echo", head.Target);
        Assert.AreEqual("127.0.0.1:18050", head.Authority);
        Assert.AreEqual(5L, head.ContentLength);
        Assert.AreEqual("200", response.Status);
        CollectionAssert.AreEqual(new[] { "content-type: text/plain" }, response.RegularFields);
        Assert.AreEqual("echo hello", response.BodyText);
        Assert.IsTrue(response.Fin);
        Assert.IsNull(client.StopSendingCode(0), "The request was read to its end.");
        Assert.IsNull(client.CloseCode);
    }

    [TestMethod]
    public async Task HasClientStoppedAnswer_IsTrueOnlyOnceTheClientsStopSendingArrived_AndAWriteThenThrows()
    {
        using var client = new Http3TestQuicClient();
        var sawNone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            sawNone.SetResult(!stream.HasClientStoppedAnswer);
            await stream.ReadBodyAsync(token);
            try
            {
                await stream.WriteDataAsync("hi"u8.ToArray(), endStream: true, token);
                stopped.SetResult(false);
            }
            catch (InvalidOperationException)
            {
                stopped.SetResult(stream.HasClientStoppedAnswer);
            }
        });
        await StartAsync(client, handler);
        client.Send(0, client.Request("PUT", "/", ("content-length", "2")));
        Assert.IsTrue(await sawNone.Task.WaitAsync(TimeSpan.FromSeconds(30), Token));

        client.StopSending(0);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);
        client.Send(0, Http3TestQuicClient.Frame(0x00, "go"u8.ToArray()), fin: true);

        Assert.IsTrue(await stopped.Task.WaitAsync(TimeSpan.FromSeconds(30), Token));
    }

    [TestMethod]
    public async Task ServeAsync_HandlerReturnsWithTheBodyUnread_StopsTheRequestWithNoError()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler((stream, token) =>
            stream.WriteHeadersAsync([new(":status", "204")], endStream: true, token));
        await StartAsync(client, handler);

        client.Send(0, client.Request("PUT", "/", ("content-length", "100")));
        await client.UntilAsync(() => client.StopSendingCode(0) is not null, Token);

        Assert.AreEqual("204", client.Response(0).Status);
        Assert.AreEqual(H3NoError, client.StopSendingCode(0));
        Assert.IsNull(client.ResetCode(0));
    }

    [TestMethod]
    public async Task ServeAsync_HandlerResetsTheStream_ResetsAndStopsItOnceWithTheCode()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler((stream, token) =>
            stream.ResetAsync(Http3ErrorCode.MessageError, "the test refused it", token));
        var log = new RecordingExchangeLog();
        await StartAsync(client, handler, log: log);

        client.Send(0, client.Request("PUT", "/", ("content-length", "100")));
        await client.UntilAsync(() => client.StopSendingCode(0) is not null, Token);

        Assert.AreEqual(H3MessageError, client.ResetCode(0));
        Assert.AreEqual(H3MessageError, client.StopSendingCode(0));
        Assert.IsTrue(log.Notes.Contains("Stream 0 was reset with MessageError: the test refused it."));
    }

    [TestMethod]
    public async Task ServeAsync_HandlerResetsTheResponseAlone_ConnectionStopsTheStillArrivingRequestWithNoError()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            await stream.WriteHeadersAsync([new(":status", "200")], endStream: false, token);
            await stream.ResetResponseAsync(Http3ErrorCode.InternalError, token);
        });
        await StartAsync(client, handler);

        client.Send(0, client.Request("PUT", "/", ("content-length", "100")));
        await client.UntilAsync(() => client.StopSendingCode(0) is not null, Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
        Assert.AreEqual(H3NoError, client.StopSendingCode(0));
    }

    [TestMethod]
    public async Task ServeAsync_BodyWrittenThroughTheResponseBodyStream_GoesOutAsDataFramesThenFin()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            await stream.WriteHeadersAsync([new(":status", "200")], endStream: false, token);
            await stream.WriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: false, token);
            await using (var body = stream.CreateResponseBodyStream())
            {
                await body.WriteAsync(Encoding.ASCII.GetBytes("one "), token);
                await body.WriteAsync(Encoding.ASCII.GetBytes("two"), token);
            }

            await stream.WriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: true, token);
        });
        await StartAsync(client, handler);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        var frames = Http3TestQuicClient.ReadFrames(client.StreamSent(0).Data);
        CollectionAssert.AreEqual(new[] { Http3FrameType.Headers, Http3FrameType.Data, Http3FrameType.Data }, frames.Select(frame => frame.Type).ToArray());
        Assert.AreEqual("one two", client.Response(0).BodyText);
        Assert.IsTrue(client.Response(0).Fin);
    }

    [TestMethod]
    public async Task ServeAsync_RequestStreamResetMidBody_EndsTheBodyEarlyWithNoContentLengthMismatch()
    {
        using var client = new Http3TestQuicClient();
        var firstPiece = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource<(bool EndedEarly, bool Mismatch, byte[]? After)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            await stream.ReadBodyAsync(token);
            firstPiece.SetResult();
            await ReadBodyAsync(stream, token);
            ended.SetResult((stream.HasRequestBodyEndedEarly, stream.HasContentLengthMismatch, await stream.ReadBodyAsync(token)));
        });
        await StartAsync(client, handler);

        client.Send(0, [.. client.Request("PUT", "/", ("content-length", "10")), .. Http3TestQuicClient.Frame(Http3FrameType.Data, [1, 2, 3])]);
        await firstPiece.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        client.Reset(0);
        var (endedEarly, mismatch, after) = await ended.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.IsTrue(endedEarly);
        Assert.IsFalse(mismatch);
        Assert.IsNull(after);
    }

    [TestMethod]
    public async Task ServeAsync_HeadersFrameLongerThanMaxMessageWithNoServerField_Answers431WithContentLengthAlone()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler((_, _) => throw new AssertFailedException("The request must not reach the handler."));
        await StartAsync(client, handler, ExchangeLimits.Default with { MaxMessageBytes = 200 });

        client.Send(0, client.Request("GET", "/", ("x-long", new string('a', 300))), fin: true);
        await client.UntilAsync(() => client.StopSendingCode(0) is not null, Token);

        var refused = client.Response(0);
        Assert.AreEqual("431", refused.Status);
        CollectionAssert.AreEqual(new[] { "content-length: 0" }, refused.RegularFields);
        Assert.AreEqual(H3NoError, client.StopSendingCode(0));
    }

    [TestMethod]
    public async Task ServeAsync_RequestAndResponse_ReportDecodedHeadersAndDataThroughTheSink()
    {
        using var client = new Http3TestQuicClient();
        var sink = new UnitTestRecordingDecryptedBytesSink();
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            await ReadBodyAsync(stream, token);
            await stream.WriteHeadersAsync([new(":status", "200"), new("content-type", "text/plain")], endStream: false, token);
            await stream.WriteDataAsync(Encoding.ASCII.GetBytes("world"), endStream: true, token);
        });
        await StartAsync(client, handler, sink: sink);

        client.Send(0, [.. client.Request("POST", "/echo", ("content-length", "5")), .. Http3TestQuicClient.Frame(Http3FrameType.Data, Encoding.ASCII.GetBytes("hello"))], fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        var entries = sink.Entries;
        var requestHeaders = entries.Single(entry => entry is { IsReceived: true, Layer: ExchangeBytesLayer.Decoded });
        var text = Encoding.UTF8.GetString(requestHeaders.Bytes);
        Assert.AreEqual(0L, requestHeaders.StreamId);
        Assert.IsTrue(text.StartsWith(":method: POST\r\n", StringComparison.Ordinal), text);
        StringAssert.Contains(text, "\r\n:path: /echo\r\n");
        StringAssert.Contains(text, "content-length: 5\r\n");
        Assert.IsTrue(text.EndsWith("\r\n\r\n", StringComparison.Ordinal), text);
        var responseHeaders = entries.Single(entry => entry is { IsReceived: false, Layer: ExchangeBytesLayer.Decoded });
        Assert.AreEqual(0L, responseHeaders.StreamId);
        Assert.AreEqual(":status: 200\r\ncontent-type: text/plain\r\n\r\n", Encoding.UTF8.GetString(responseHeaders.Bytes));
        var received = entries.Single(entry => entry is { IsReceived: true, Layer: ExchangeBytesLayer.Decrypted });
        Assert.AreEqual("hello", Encoding.ASCII.GetString(received.Bytes));
        Assert.AreEqual(0L, received.StreamId);
        Assert.IsTrue(received.IsFramePayload, "a DATA payload is not the stream's next bytes");
        var sent = entries.Single(entry => entry is { IsReceived: false, Layer: ExchangeBytesLayer.Decrypted });
        Assert.AreEqual("world", Encoding.ASCII.GetString(sent.Bytes));
        Assert.AreEqual(0L, sent.StreamId);
    }

    [TestMethod]
    public async Task ServeAsync_RecordingSinkAndDiscardingSink_SendTheSameFrames()
    {
        var withRecording = await AnswerAsync(new UnitTestRecordingDecryptedBytesSink());
        var withDiscarding = await AnswerAsync(null);

        Assert.AreEqual(withDiscarding.Status, withRecording.Status);
        CollectionAssert.AreEqual(withDiscarding.RegularFields.ToArray(), withRecording.RegularFields.ToArray());
        Assert.AreEqual(withDiscarding.BodyText, withRecording.BodyText);
        Assert.AreEqual("ok", withRecording.BodyText);
    }

    private async Task<Http3TestResponse> AnswerAsync(IDecryptedBytesSink? sink)
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            await stream.WriteHeadersAsync([new(":status", "200"), new("x-a", "b")], endStream: false, token);
            await stream.WriteDataAsync(Encoding.ASCII.GetBytes("ok"), endStream: true, token);
        });
        await StartAsync(client, handler, sink: sink);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        return client.Response(0);
    }

    [TestMethod]
    public void Constructor_NullArgument_Throws()
    {
        var handler = new UnitTestRequestStreamHandler((_, _) => Task.CompletedTask);
        var context = Context(new RecordingExchangeLog(), TimeProvider.System, ExchangeLimits.Default);

        Assert.ThrowsExactly<ArgumentNullException>(() => new Http3ConnectionServer(null!, new Http3ServerOptions(), context));
        Assert.ThrowsExactly<ArgumentNullException>(() => new Http3ConnectionServer(handler, null!, context));
        Assert.ThrowsExactly<ArgumentNullException>(() => new Http3ConnectionServer(handler, new Http3ServerOptions(), null!));
    }

    // ADR-0198, decision 4: RESET_STREAM H3_INTERNAL_ERROR (RFC 9114 sections 8 and 8.1), and the
    // connection carries on: no CONNECTION_CLOSE.
    [TestMethod]
    public async Task ServeAsync_HandlerThrowingBeforeAnswering_ResetsTheStreamInternalErrorAndKeepsTheConnection()
    {
        using var client = new Http3TestQuicClient();
        var log = new RecordingExchangeLog();
        await StartAsync(client, new UnitTestRequestStreamHandler((_, _) => throw new InvalidOperationException("boom")), log: log);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
        Assert.IsNull(client.StopSendingCode(0), "The request had ended.");
        Assert.IsNull(client.CloseCode);
        CollectionAssert.Contains(log.Notes.ToArray(), "Exchange 1 reset a stream because the protocol server threw InvalidOperationException: boom (stream 0)");
    }

    [TestMethod]
    public async Task ServeAsync_HandlerThrowingWithTheRequestStillArriving_ResetsAndStopsItWithInternalError()
    {
        using var client = new Http3TestQuicClient();
        await StartAsync(client, new UnitTestRequestStreamHandler((_, _) => throw new IOException("gone")));

        client.Send(0, client.Request("PUT", "/", ("content-length", "100")));
        await client.UntilAsync(() => client.StopSendingCode(0) is not null, Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
        Assert.AreEqual(H3InternalError, client.StopSendingCode(0));
    }

    [TestMethod]
    public async Task ServeAsync_AHandlerThatThrew_LeavesTheNextRequestAnswered()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler((stream, token) => stream.Id == 0
            ? throw new InvalidOperationException("boom")
            : stream.WriteHeadersAsync([new(":status", "200")], endStream: true, token));
        await StartAsync(client, handler);

        client.Send(0, client.Request("GET", "/throw"), fin: true);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);
        client.Send(4, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.HasEnded(4), Token);

        Assert.AreEqual("200", client.Response(4).Status);
        Assert.IsNull(client.ResetCode(4));
        Assert.IsNull(client.CloseCode);
    }

    [TestMethod]
    public async Task ServeAsync_HandlerThrowingAfterItsHeaders_ResetsTheStreamInternalError()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            await stream.WriteHeadersAsync([new(":status", "200")], endStream: false, token);
            throw new InvalidOperationException("boom");
        });
        await StartAsync(client, handler);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
        Assert.IsNull(client.CloseCode);
    }

    // A handler's own cancellation, with nothing cut off, is a throw like any other.
    [TestMethod]
    public async Task ServeAsync_HandlerThrowingACancellationOfItsOwn_ResetsTheStreamInternalError()
    {
        using var client = new Http3TestQuicClient();
        await StartAsync(client, new UnitTestRequestStreamHandler((_, _) => throw new OperationCanceledException()));

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "ended by HEADERS")]
    [DataRow(false, DisplayName = "ended by DATA")]
    public async Task ServeAsync_HandlerThrowingAfterItsAnswerEnded_StopsTheArrivingRequestWithNoErrorAndSendsNoReset(bool endedByHeaders)
    {
        using var client = new Http3TestQuicClient();
        var log = new RecordingExchangeLog();
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            await stream.WriteHeadersAsync([new(":status", "403")], endStream: endedByHeaders, token);
            await stream.WriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: !endedByHeaders, token);
            throw new InvalidOperationException("boom");
        });
        await StartAsync(client, handler, log: log);

        client.Send(0, client.Request("PUT", "/", ("content-length", "100")));
        await client.UntilAsync(() => client.StopSendingCode(0) is not null, Token);

        Assert.AreEqual(H3NoError, client.StopSendingCode(0));
        Assert.IsNull(client.ResetCode(0));
        CollectionAssert.Contains(log.Notes.ToArray(), "Exchange 1 sent no INTERNAL_ERROR although the protocol server threw InvalidOperationException: boom (stream 0)");
    }

    [TestMethod]
    public async Task ServeAsync_HandlerThrowingAfterResettingItsStream_SendsNoSecondCode()
    {
        using var client = new Http3TestQuicClient();
        var log = new RecordingExchangeLog();
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            await stream.ResetAsync(Http3ErrorCode.MessageError, "the test refused it", token);
            throw new InvalidOperationException("boom");
        });
        await StartAsync(client, handler, log: log);

        client.Send(0, client.Request("PUT", "/", ("content-length", "100")));
        await client.UntilAsync(() => log.Notes.Any(note => note.Contains("sent no INTERNAL_ERROR", StringComparison.Ordinal)), Token);
        client.Send(4, client.Request("PUT", "/", ("content-length", "100")));
        await client.UntilAsync(() => client.StopSendingCode(4) is not null, Token);

        Assert.AreEqual(H3MessageError, client.ResetCode(0));
        Assert.AreEqual(H3MessageError, client.StopSendingCode(0));
    }

    [TestMethod]
    public async Task ServeAsync_HandlerThrowingAfterTheClientStoppedItsAnswer_StopsTheRequestWithNoErrorOnly()
    {
        using var client = new Http3TestQuicClient();
        var log = new RecordingExchangeLog();
        var answerWasStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            // One write, then nothing until the server has answered the client's STOP_SENDING: a handler
            // that writes in a loop fills the congestion window with tiny packets under load, so the
            // server's RESET_STREAM can never go out and the test never sees it.
            await stream.WriteDataAsync(new byte[1], endStream: false, token);
            await answerWasStopped.Task.WaitAsync(token);
            try
            {
                await stream.WriteDataAsync(new byte[1], endStream: false, token);
            }
            catch (InvalidOperationException)
            {
                throw new NotSupportedException("boom");
            }
        });
        await StartAsync(client, handler, log: log);

        client.Send(0, client.Request("PUT", "/", ("content-length", "100")));
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0, Token);
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicStopSendingFrame(0, 0x10c)));
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);
        answerWasStopped.SetResult();
        await client.UntilAsync(() => client.StopSendingCode(0) is not null, Token);

        Assert.AreEqual(H3NoError, client.StopSendingCode(0));
        Assert.AreEqual(0x10cUL, client.ResetCode(0), "QUIC answered the client's STOP_SENDING with its own code.");
        CollectionAssert.Contains(log.Notes.ToArray(), "Exchange 1 sent no INTERNAL_ERROR although the protocol server threw NotSupportedException: boom (stream 0)");
    }

    [TestMethod]
    public async Task ServeAsync_HandlerThrowingOnceTheExchangeIsCancelled_SendsNoReset()
    {
        using var client = new Http3TestQuicClient();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var log = new RecordingExchangeLog();
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (_, token) =>
        {
            waiting.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new InvalidOperationException("boom");
        });
        var time = UnitTestExtendedConnect.NewClock();
        var context = Context(log, time, ExchangeLimits.Default) with { CancellationToken = exchange.Token };
        _ = client.Serve(new Http3ConnectionServer(handler, new Http3ServerOptions(), context), time, Token);
        await client.OpenAsync(Token);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await exchange.CancelAsync();
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.IsNull(client.ResetCode(0));
        CollectionAssert.Contains(log.Notes.ToArray(), "Exchange 1 sent no INTERNAL_ERROR although the protocol server threw InvalidOperationException: boom (stream 0)");
    }

    // The exchange is cancelled between the note and the reset: the cut-off reset has nobody to reach.
    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledUnderTheReset_EndsAsACancellation()
    {
        using var client = new Http3TestQuicClient();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var log = new UnitTestCancellingExchangeLog(exchange, "reset a stream because");
        var time = UnitTestExtendedConnect.NewClock();
        var context = Context(log, time, ExchangeLimits.Default) with { CancellationToken = exchange.Token };
        _ = client.Serve(new Http3ConnectionServer(new UnitTestRequestStreamHandler((_, _) => throw new InvalidOperationException("boom")), new Http3ServerOptions(), context), time, Token);
        await client.OpenAsync(Token);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.AreEqual(H3NoError, client.CloseCode);
        Assert.IsNull(client.ResetCode(0));
    }

    // A write the closing connection refuses is the connection's end, not the handler's fault.
    [TestMethod]
    public async Task ServeAsync_WriteRefusedOnceTheClientClosedTheConnection_IsNotNotedAsAThrow()
    {
        using var client = new Http3TestQuicClient();
        var log = new RecordingExchangeLog();
        var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            try
            {
                while (true)
                {
                    await stream.WriteDataAsync(new byte[1], endStream: false, token);
                    await Task.Yield();
                }
            }
            catch (OperationCanceledException)
            {
                refused.SetResult();
                throw;
            }
        });
        var time = UnitTestExtendedConnect.NewClock();
        _ = client.Serve(new Http3ConnectionServer(handler, new Http3ServerOptions(), Context(log, time, ExchangeLimits.Default)), time, Token);
        await client.OpenAsync(Token);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0, Token);
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicConnectionCloseFrame(true, H3NoError, 0, ReadOnlyMemory<byte>.Empty)));
        await refused.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        time.Advance(TimeSpan.FromMinutes(1));
        await client.Serving!.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.IsFalse(log.Notes.Any(note => note.Contains("protocol server threw", StringComparison.Ordinal)));
        Assert.IsNull(client.ResetCode(0));
    }

    // ADR-0198, amendment 2: a stream the shutdown grace is still serving is reset like any other.
    [TestMethod]
    public async Task ServeAsync_HandlerThrowingDuringTheShutdownGrace_ResetsTheStreamInternalError()
    {
        using var client = new Http3TestQuicClient();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (_, _) =>
        {
            waiting.SetResult();
            await released.Task;
            throw new InvalidOperationException("boom");
        });
        var time = UnitTestExtendedConnect.NewClock();
        var context = Context(new RecordingExchangeLog(), time, ExchangeLimits.Default) with { CancellationToken = exchange.Token };
        _ = client.Serve(new Http3ConnectionServer(handler, new Http3ServerOptions { ShutdownGrace = TimeSpan.FromMinutes(5) }, context), time, Token);
        await client.OpenAsync(Token);

        client.Send(0, client.Request("GET", "/"), fin: true);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await exchange.CancelAsync();
        released.SetResult();
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
    }

    // A throw before the request reaches any handler: the stream says whether the request still arrives.
    [TestMethod]
    [DataRow(true, null, DisplayName = "the request ended")]
    [DataRow(false, 0x102UL, DisplayName = "the request still arriving")]
    public async Task ServeAsync_ThrowBeforeTheHandlerIsReached_ResetsTheStreamInternalError(bool requestEnded, ulong? stopSendingCode)
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestRequestStreamHandler((_, _) => throw new AssertFailedException("The request must not reach the handler."));
        await StartAsync(client, handler, sink: new UnitTestThrowingDecryptedBytesSink());

        client.Send(0, client.Request("GET", "/"), fin: requestEnded);
        await client.UntilAsync(() => client.ResetCode(0) is not null && (stopSendingCode is null || client.StopSendingCode(0) is not null), Token);

        Assert.AreEqual(H3InternalError, client.ResetCode(0));
        Assert.AreEqual(stopSendingCode, client.StopSendingCode(0));
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledOnALiveConnection_NotesGoAwayOnceTheFrameIsWritten()
    {
        using var client = new Http3TestQuicClient();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var controlStreamAtTheNote = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new UnitTestCallbackExchangeLog(note =>
        {
            if (note.Contains("sent GOAWAY", StringComparison.Ordinal))
            {
                // A condition that already holds only takes what the server has sent, and completes at once.
                Assert.IsTrue(client.UntilAsync(() => true, Token).IsCompletedSuccessfully);
                controlStreamAtTheNote.SetResult(Convert.ToHexString(client.StreamSent(Http3TestQuicClient.ServerControlStreamId).Data));
            }
        });
        var time = UnitTestExtendedConnect.NewClock();
        var context = Context(log, time, ExchangeLimits.Default) with { CancellationToken = exchange.Token };
        _ = client.Serve(new Http3ConnectionServer(new UnitTestRequestStreamHandler((_, _) => Task.CompletedTask), new Http3ServerOptions(), context), time, Token);
        await client.OpenAsync(Token);
        await client.UntilAsync(() => client.StreamSent(11).Data.Length == 1, Token);

        await exchange.CancelAsync();
        var sentAtTheNote = await controlStreamAtTheNote.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.EndsWith("070100", sentAtTheNote, "GOAWAY naming stream 0 is on the control stream when the note says it was sent.");
        CollectionAssert.Contains(log.Notes.ToArray(), "The exchange was cancelled; sent GOAWAY 0 and closed the HTTP/3 connection with H3_NO_ERROR.");
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledAfterTheConnectionWasDiscarded_NotesNoGoAway()
    {
        var log = await ServeUntilTheIdleConnectionIsDiscardedAsync(shutdownGrace: null, goAwayIsSentFirst: false);

        Assert.IsFalse(log.Notes.Any(note => note.Contains("GOAWAY", StringComparison.Ordinal)), string.Join('\n', log.Notes));
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionDiscardedDuringTheShutdownGrace_NotesTheGoAwayButNoCloseOfItsOwn()
    {
        var log = await ServeUntilTheIdleConnectionIsDiscardedAsync(shutdownGrace: TimeSpan.FromHours(10), goAwayIsSentFirst: true);

        CollectionAssert.Contains(log.Notes.ToArray(), "The exchange was cancelled; sent GOAWAY 4, and the connection ended before the server could close it.");
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionErrorOnALiveConnection_NotesTheCloseOnceItIsSent()
    {
        using var client = new Http3TestQuicClient();
        var closeCodeAtTheNote = new TaskCompletionSource<ulong?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new UnitTestCallbackExchangeLog(note =>
        {
            if (note.StartsWith("the test broke a rule", StringComparison.Ordinal))
            {
                // A condition that already holds only takes what the server has sent, and completes at once.
                Assert.IsTrue(client.UntilAsync(() => true, Token).IsCompletedSuccessfully);
                closeCodeAtTheNote.SetResult(client.CloseCode);
            }
        });
        var time = UnitTestExtendedConnect.NewClock();
        var handler = new UnitTestRequestStreamHandler((_, _) => throw new Http3ConnectionException(Http3ErrorCode.InternalError, "the test broke a rule"));
        _ = client.Serve(new Http3ConnectionServer(handler, new Http3ServerOptions(), Context(log, time, ExchangeLimits.Default)), time, Token);
        await client.OpenAsync(Token);

        client.Send(0, client.Request("GET", "/"), fin: true);
        // The note reads the client on the server's thread, so this thread leaves the client alone until then (BL-3076).
        var sentAtTheNote = await closeCodeAtTheNote.Task.WaitAsync(TimeSpan.FromMinutes(2), Token);
        await client.FinishAsync(Token);

        Assert.AreEqual(H3InternalError, sentAtTheNote, "CONNECTION_CLOSE is sent when the note says the connection was closed.");
        CollectionAssert.Contains(log.Notes.ToArray(), "the test broke a rule; closed the HTTP/3 connection with InternalError.");
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionErrorAfterTheConnectionWasDiscarded_NotesTheReasonAndNoClose()
    {
        using var client = new Http3TestQuicClient();
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (_, _) =>
        {
            waiting.SetResult();
            await release.Task;
            throw new Http3ConnectionException(Http3ErrorCode.InternalError, "the test broke a rule");
        });
        var log = new UnitTestCallbackExchangeLog(_ => { });
        var time = UnitTestExtendedConnect.NewClock();
        var serving = client.Serve(new Http3ConnectionServer(handler, new Http3ServerOptions(), Context(log, time, ExchangeLimits.Default)), time, Token);
        await client.OpenAsync(Token);
        client.Send(0, client.Request("GET", "/"), fin: true);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        await UntilTheIdleConnectionIsDiscardedAsync(client, time);
        release.SetResult();
        await serving.WaitAsync(TimeSpan.FromSeconds(30), Token);

        CollectionAssert.Contains(log.Notes.ToArray(), "the test broke a rule; the connection ended before the server could close it with InternalError.");
        Assert.IsFalse(log.Notes.Any(note => note.Contains("closed the HTTP/3 connection", StringComparison.Ordinal)), string.Join('\n', log.Notes));
    }

    // A request the handler holds on to while the exchange is cancelled and the QUIC idle timeout discards the connection.
    private async Task<UnitTestCallbackExchangeLog> ServeUntilTheIdleConnectionIsDiscardedAsync(TimeSpan? shutdownGrace, bool goAwayIsSentFirst)
    {
        using var client = new Http3TestQuicClient();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (_, _) =>
        {
            waiting.SetResult();
            await release.Task;
        });
        var log = new UnitTestCallbackExchangeLog(_ => { });
        var time = UnitTestExtendedConnect.NewClock();
        var context = Context(log, time, ExchangeLimits.Default) with { CancellationToken = exchange.Token };
        var serving = client.Serve(new Http3ConnectionServer(handler, new Http3ServerOptions { ShutdownGrace = shutdownGrace }, context), time, Token);
        await client.OpenAsync(Token);
        client.Send(0, client.Request("GET", "/"), fin: true);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        await exchange.CancelAsync();
        if (goAwayIsSentFirst)
        {
            await client.UntilAsync(() => Convert.ToHexString(client.StreamSent(Http3TestQuicClient.ServerControlStreamId).Data).EndsWith("070104", StringComparison.Ordinal), Token);
        }

        await UntilTheIdleConnectionIsDiscardedAsync(client, time);
        release.SetResult();
        await serving.WaitAsync(TimeSpan.FromSeconds(30), Token);

        return log;
    }

    private Task UntilTheIdleConnectionIsDiscardedAsync(Http3TestQuicClient client, ManualTimeProvider time) =>
        client.UntilAsync(
            () =>
            {
                time.Advance(TimeSpan.FromMinutes(1));
                return client.ApplicationConnection!.Ended.IsCancellationRequested;
            },
            Token);

    /// <summary>Records every note and hands it to <paramref name="noted"/> as it is written.</summary>
    private sealed class UnitTestCallbackExchangeLog(Action<string> noted) : IExchangeLog
    {
        private readonly ConcurrentQueue<string> notes = new();

        public IEnumerable<string> Notes => notes;

        public void BytesReceived(ReadOnlySpan<byte> bytes)
        {
        }

        public void BytesSent(ReadOnlySpan<byte> bytes)
        {
        }

        public void Note(string text)
        {
            notes.Enqueue(text);
            noted(text);
        }
    }

    /// <summary>Throws as the decoded request header list is reported.</summary>
    private sealed class UnitTestThrowingDecryptedBytesSink : IDecryptedBytesSink
    {
        public void Received(ExchangeBytesLayer layer, long? streamId, ReadOnlySpan<byte> bytes) => throw new InvalidOperationException("boom");

        public void Sent(ExchangeBytesLayer layer, long? streamId, ReadOnlySpan<byte> bytes)
        {
        }
    }

    /// <summary>Cancels <paramref name="source"/> as a note containing <paramref name="trigger"/> is written.</summary>
    private sealed class UnitTestCancellingExchangeLog(CancellationTokenSource source, string trigger) : IExchangeLog
    {
        public void BytesReceived(ReadOnlySpan<byte> bytes)
        {
        }

        public void BytesSent(ReadOnlySpan<byte> bytes)
        {
        }

        public void Note(string text)
        {
            if (text.Contains(trigger, StringComparison.Ordinal))
            {
                source.Cancel();
            }
        }
    }

    // A client bidirectional stream claimed by signal 0x41 naming no open session is a request stream too.
    [TestMethod]
    [DataRow("nothing", 0x102UL, 0x102UL, DisplayName = "untouched")]
    [DataRow("fin", null, 0x100UL, DisplayName = "after its FIN")]
    [DataRow("reset", 0x10eUL, 0x100UL, DisplayName = "after a reset")]
    [DataRow("resetAt", 0x10eUL, 0x100UL, DisplayName = "after a reset at")]
    [DataRow("stop", 0x102UL, 0x10eUL, DisplayName = "after STOP_SENDING")]
    public async Task ServeAsync_SessionStreamHandlerThrowing_EndsWhatTheHandlerLeftOpen(string first, ulong? resetCode, ulong stopSendingCode)
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestThrowingSessionStreamHandler(first);
        await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token);

        client.Send(0, Convert.FromHexString("4041" + "04"));
        await client.UntilAsync(() => client.StopSendingCode(0) is not null && (resetCode is null || client.ResetCode(0) is not null), Token);

        Assert.AreEqual(resetCode, client.ResetCode(0));
        Assert.AreEqual(stopSendingCode, client.StopSendingCode(0));
        Assert.IsNull(client.CloseCode);
    }

    /// <summary>Claims streams with signal 0x41, does <paramref name="first"/> to one naming no session, then throws.</summary>
    private sealed class UnitTestThrowingSessionStreamHandler(string first) : IHttp3ExtendedConnectHandler
    {
        public string Protocol => "webtransport-h3";

        public ulong? BidirectionalStreamSignal => UnitTestExtendedConnectHandler.WebTransportSignal;

        public ulong? UnidirectionalStreamType => null;

        public Task ServeSessionAsync(Http3ExtendedConnectSession session, CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task ServeStreamWithoutSessionAsync(Http3SessionStream stream, CancellationToken cancellationToken)
        {
            await (first switch
            {
                "fin" => stream.WriteAsync(ReadOnlyMemory<byte>.Empty, true, cancellationToken),
                "reset" => stream.ResetAsync(0x10e, cancellationToken),
                "resetAt" => stream.ResetAtAsync(0x10e, 0, cancellationToken),
                "stop" => stream.StopSendingAsync(0x10e, cancellationToken),
                _ => ValueTask.CompletedTask,
            });
            throw new InvalidOperationException("boom");
        }
    }

    // ADR-0198, amendment 3: client unidirectional stream 6, one of the three the server allows, left
    // free by opening no QPACK streams, of WebTransport's type 0x54 naming session 0, which is not open.
    private const ulong SessionUnidirectionalStreamId = Http3TestQuicClient.EncoderStreamId;

    [TestMethod]
    public async Task ServeAsync_UnidirectionalStreamHandlerThrowing_StopsTheStreamInternalErrorAndKeepsTheConnection()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestThrowingUnidirectionalStreamHandler((_, _) => throw new InvalidOperationException("boom"));
        var log = await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token, openQpackStreams: false);

        client.Send(SessionUnidirectionalStreamId, Convert.FromHexString("4054" + "00"));
        await client.UntilAsync(() => client.StopSendingCode(SessionUnidirectionalStreamId) is not null, Token);

        Assert.AreEqual(H3InternalError, client.StopSendingCode(SessionUnidirectionalStreamId));
        Assert.IsNull(client.CloseCode);
        CollectionAssert.Contains(log.Notes.ToArray(), "Exchange 1 reset a stream because the protocol server threw InvalidOperationException: boom (stream 6)");
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the handler stopped it")]
    [DataRow(true, DisplayName = "the client's FIN was read")]
    public async Task ServeAsync_UnidirectionalStreamHandlerThrowingWithNothingLeftToStop_SendsNoInternalError(bool clientEnded)
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestThrowingUnidirectionalStreamHandler(async (stream, token) =>
        {
            if (clientEnded)
            {
                while (await stream.ReadAsync(new byte[8], token) > 0)
                {
                }
            }
            else
            {
                await stream.StopSendingAsync(0x10e, token);
            }

            throw new OperationCanceledException("boom");
        });
        var log = await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token, openQpackStreams: false);

        client.Send(SessionUnidirectionalStreamId, Convert.FromHexString("4054" + "00"), fin: clientEnded);
        await client.UntilAsync(
            () => log.Notes.Any(note => note.Contains("protocol server threw", StringComparison.Ordinal))
                && (clientEnded || client.StopSendingCode(SessionUnidirectionalStreamId) is not null),
            Token);

        CollectionAssert.Contains(log.Notes.ToArray(), "Exchange 1 sent no INTERNAL_ERROR although the protocol server threw OperationCanceledException: boom (stream 6)");
        Assert.AreEqual(clientEnded ? null : 0x10eUL, client.StopSendingCode(SessionUnidirectionalStreamId));
        Assert.IsNull(client.CloseCode);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "ending in the cancellation")]
    [DataRow(true, DisplayName = "throwing a fault of its own")]
    public async Task ServeAsync_UnidirectionalStreamHandlerCutOffByTheExchangesCancellation_SendsNoStopSending(bool throwsAFault)
    {
        using var client = new Http3TestQuicClient();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestThrowingUnidirectionalStreamHandler(async (_, token) =>
        {
            waiting.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (throwsAFault)
            {
                throw new InvalidOperationException("boom");
            }

            token.ThrowIfCancellationRequested();
        });
        var log = await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token, openQpackStreams: false, exchangeToken: exchange.Token);

        client.Send(SessionUnidirectionalStreamId, Convert.FromHexString("4054" + "00"));
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await exchange.CancelAsync();
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.IsNull(client.StopSendingCode(SessionUnidirectionalStreamId));
        Assert.AreEqual(
            throwsAFault,
            log.Notes.Contains("Exchange 1 sent no INTERNAL_ERROR although the protocol server threw InvalidOperationException: boom (stream 6)"));
    }

    // The exchange is cancelled between the note and the STOP_SENDING, which then has nobody to reach.
    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledUnderTheStopSending_EndsAsACancellation()
    {
        using var client = new Http3TestQuicClient();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var log = new UnitTestCancellingExchangeLog(exchange, "reset a stream because");
        var time = UnitTestExtendedConnect.NewClock();
        var context = Context(log, time, ExchangeLimits.Default) with { CancellationToken = exchange.Token };
        var handler = new UnitTestThrowingUnidirectionalStreamHandler((_, _) => throw new InvalidOperationException("boom"));
        var requestHandler = new UnitTestRequestStreamHandler((_, _) => Task.CompletedTask);
        _ = client.Serve(new Http3ConnectionServer(requestHandler, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, context), time, Token);
        await client.OpenAsync(Token, openQpackStreams: false);

        client.Send(SessionUnidirectionalStreamId, Convert.FromHexString("4054" + "00"));
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.AreEqual(H3NoError, client.CloseCode);
        Assert.IsNull(client.StopSendingCode(SessionUnidirectionalStreamId));
    }

    // A call the closing connection refuses is the connection's end, not the handler's fault.
    [TestMethod]
    public async Task ServeAsync_UnidirectionalStreamHandlerRefusedByTheClosingConnection_IsNotNotedAsAThrow()
    {
        using var client = new Http3TestQuicClient();
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestThrowingUnidirectionalStreamHandler((_, _) =>
        {
            called.SetResult();
            throw new OperationCanceledException(client.ApplicationConnection!.Ended);
        });
        var log = await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token, openQpackStreams: false);

        client.Send(SessionUnidirectionalStreamId, Convert.FromHexString("4054" + "00"));
        await called.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        client.Send(0, UnitTestExtendedConnect.Connect(client, "unserved"));
        await client.UntilAsync(() => client.HasEnded(0), Token);

        Assert.IsFalse(log.Notes.Any(note => note.Contains("protocol server threw", StringComparison.Ordinal)));
        Assert.IsNull(client.StopSendingCode(SessionUnidirectionalStreamId));
        Assert.IsNull(client.CloseCode);
    }

    [TestMethod]
    public async Task ServeAsync_UnidirectionalStreamNamingNoClientBidirectionalStream_ClosesTheConnectionWithIdError()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestThrowingUnidirectionalStreamHandler((_, _) => Task.CompletedTask);
        await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token, openQpackStreams: false);

        client.Send(SessionUnidirectionalStreamId, Convert.FromHexString("4054" + "01"));
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.AreEqual(0x108UL, client.CloseCode);
    }

    /// <summary>Claims unidirectional streams of type 0x54 and runs the test's script for one naming no open session.</summary>
    private sealed class UnitTestThrowingUnidirectionalStreamHandler(Func<Http3SessionStream, CancellationToken, Task> script) : IHttp3ExtendedConnectHandler
    {
        public string Protocol => "webtransport-h3";

        public ulong? BidirectionalStreamSignal => null;

        public ulong? UnidirectionalStreamType => UnitTestExtendedConnectHandler.WebTransportStreamType;

        public Task ServeSessionAsync(Http3ExtendedConnectSession session, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ServeStreamWithoutSessionAsync(Http3SessionStream stream, CancellationToken cancellationToken) => script(stream, cancellationToken);
    }

    [TestMethod]
    public async Task WriteHeadersAsync_NullFieldLines_Throws()
    {
        using var client = new Http3TestQuicClient();
        var thrown = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestRequestStreamHandler(async (stream, token) =>
        {
            thrown.SetResult(await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => stream.WriteHeadersAsync(null!, endStream: true, token)));
            await stream.WriteHeadersAsync([new(":status", "204")], endStream: true, token);
        });
        await StartAsync(client, handler);

        client.Send(0, client.Request("GET", "/"), fin: true);

        Assert.IsNotNull(await thrown.Task.WaitAsync(TimeSpan.FromSeconds(30), Token));
    }

    private static async Task<string> ReadBodyAsync(Http3RequestStream stream, CancellationToken cancellationToken)
    {
        var body = new List<byte>();
        while (await stream.ReadBodyAsync(cancellationToken) is { } piece)
        {
            body.AddRange(piece);
        }

        return Encoding.ASCII.GetString([.. body]);
    }

    private async Task StartAsync(Http3TestQuicClient client, IHttp3RequestStreamHandler handler, ExchangeLimits? limits = null, RecordingExchangeLog? log = null, IDecryptedBytesSink? sink = null)
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 9, 28, 12, 0, 0, TimeSpan.Zero));
        var context = Context(log ?? new RecordingExchangeLog(), time, limits ?? ExchangeLimits.Default) with { DecryptedBytes = sink ?? DiscardingDecryptedBytesSink.Instance };
        _ = client.Serve(new Http3ConnectionServer(handler, new Http3ServerOptions(), context), time, Token);
        await client.OpenAsync(Token);
    }

    private static ExchangeContext Context(IExchangeLog log, TimeProvider time, ExchangeLimits limits) => new(
        1,
        new ListenUrl("https", "127.0.0.1", 18050).WithBoundPort(18050),
        new IPEndPoint(IPAddress.Loopback, 18050),
        new IPEndPoint(IPAddress.Loopback, 50000),
        log,
        time,
        CancellationToken.None)
    {
        Limits = limits,
    };
}

/// <summary>A request stream handler that runs the test's script.</summary>
internal sealed class UnitTestRequestStreamHandler(Func<Http3RequestStream, CancellationToken, Task> script) : IHttp3RequestStreamHandler
{
    public Task ServeRequestStreamAsync(Http3RequestStream stream, CancellationToken cancellationToken) => script(stream, cancellationToken);
}
