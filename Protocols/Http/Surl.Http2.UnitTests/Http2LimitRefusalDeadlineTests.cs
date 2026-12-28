using System.Net;
using Surl.Hpack;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// <see cref="Http2RequestStream.TryWriteLimitRefusalAsync"/>: a limit's refusal on a stream has
/// one second on the exchange's clock (ADR-0006, section 5 and amendment 7), and given up on, the
/// whole connection ends with nothing more written and no abort.
/// </summary>
[TestClass]
public sealed class Http2LimitRefusalDeadlineTests
{
    // The server's SETTINGS and its acknowledgement of the client's.
    private const int OpeningWrites = 2;

    private static readonly TimeSpan JustBeforeTheDeadline = TimeSpan.FromMilliseconds(999);

    private readonly ManualTimeProvider clock = new(new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero));
    private readonly RecordingExchangeLog log = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_WrittenInTimeWithTheRequestStillArriving_ResetsTheStreamNoErrorOnce()
    {
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), new Http2TestClient().Get(1, endStream: false))]);
        var handler = new RefusingHandler();

        await Serve(connection, handler);

        Assert.IsTrue(await handler.Written.Task);
        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("413", response.Status);
        Assert.AreEqual(Http2ErrorCode.NoError, response.ResetCode);
        Assert.HasCount(1, Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2RstStreamFrame>());
    }

    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_WrittenInTimeWithTheRequestEnded_SendsNoResetAndTheConnectionCarriesOn()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1))]);
        var handler = new RefusingHandler();

        await Serve(connection, handler);

        Assert.IsTrue(await handler.Written.Task);
        Assert.IsNull(Http2TestClient.Responses(connection.WrittenBytes)[1].ResetCode);
    }

    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_NotWrittenInOneSecond_EndsTheConnectionWithNothingMoreWrittenAndNoAbort()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1, "/waits"), client.Get(3));
        var connection = new StalledWriteConnection(request, OpeningWrites, peerHalfClosesWhenExhausted: false);
        var handler = new RefusingHandler();
        var serving = Serve(connection, handler);
        var refusalToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        Assert.IsFalse(await handler.Written.Task);
        await handler.OtherStreamCutOff.Task.WaitAsync(TestContext.CancellationToken);
        Assert.IsFalse(handler.SawExchangeCancelled);
        Assert.IsTrue(refusalToken.IsCancellationRequested);
        Assert.IsEmpty(Http2TestClient.Responses(connection.WrittenBytes));
        Assert.IsNull(Http2TestClient.GoAway(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
    }

    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_AStalledResetAfterTheRefusal_IsInsideTheSameSecond()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1, endStream: false));
        // The refusal's HEADERS and DATA are written; its RST_STREAM stalls.
        var connection = new StalledWriteConnection(request, OpeningWrites + 2, peerHalfClosesWhenExhausted: false);
        var handler = new RefusingHandler();
        var serving = Serve(connection, handler);
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        Assert.IsFalse(await handler.Written.Task);
        Assert.AreEqual("413", Http2TestClient.Responses(connection.WrittenBytes)[1].Status);
        Assert.IsNull(Http2TestClient.Responses(connection.WrittenBytes)[1].ResetCode);
    }

    // The read loop finds a connection error (a client may open only odd-numbered streams) while
    // the refusal is stalled, and the refusal's deadline then gives the connection up.
    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_GivenUpWithAConnectionErrorWaitingToBeAnswered_NotesTheErrorAndNoGoAway()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1), client.Get(2));
        await AssertGivenUpNotesAsync(
            request,
            ExchangeLimits.Default,
            "HEADERS on stream 2: a client opens odd-numbered streams",
            Http2ErrorCode.ProtocolError);
    }

    // The same, where the error is a limit, whose close has a deadline of its own that started later.
    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_GivenUpWithALimitWaitingToBeClosed_NotesTheLimitAndNoGoAway()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1), client.Get(3, fields: ("x-long", new string('a', 1000))));
        await AssertGivenUpNotesAsync(
            request,
            ExchangeLimits.Default with { MaxMessageBytes = 200 },
            "the header block of stream 3 is longer than the 200-byte message limit",
            Http2ErrorCode.EnhanceYourCalm);
    }

    // The client half-closes while the refusal waits for window: no more window can come, so the
    // refusal fails as any answer does, and the connection closes as the client's close closes it.
    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_TheClientClosingBeforeGrantingTheWindow_ThrowsIOException()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(
            Http2TestClient.Settings(new Http2Setting(Http2SettingIdentifier.InitialWindowSize, 0)),
            client.Get(1));
        var connection = new InMemoryConnection([request]);
        var handler = new RefusingHandler();

        await Serve(connection, handler);

        await Assert.ThrowsExactlyAsync<IOException>(() => handler.Written.Task);
    }

    // The client half-closes while the refusal's write is held: the deadline still ends the
    // connection, and its writes are not completed.
    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_NotWrittenAfterTheClientClosed_EndsWithoutCompletingWrites()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1));
        var connection = new StalledWriteConnection(request, OpeningWrites, completionIgnoresItsToken: true);
        var handler = new RefusingHandler();
        var serving = Serve(connection, handler);
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);
        await Http2TestClient.WaitUntilAsync(() => log.Notes.Any(note => note.StartsWith("The client closed", StringComparison.Ordinal)));

        await AssertEndsAfterOneSecondAsync(serving);

        Assert.IsFalse(await handler.Written.Task);
        Assert.IsFalse(connection.Aborted);
    }

    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_TheExchangeCancelledWhileItIsWritten_ThrowsOperationCanceled()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1));
        var connection = new StalledWriteConnection(request, OpeningWrites, peerHalfClosesWhenExhausted: false);
        var handler = new RefusingHandler();
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = Context() with { CancellationToken = shutdown.Token, ShutdownToken = shutdown.Token };
        var serving = new Http2ConnectionServer(handler, context, connection).ServeAsync();
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await shutdown.CancelAsync();
        await Http2TestClient.WaitUntilAsync(() =>
        {
            clock.Advance(Http2ConnectionServer.FarewellWriteDeadline);

            return serving.IsCompleted;
        });

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        await Assert.ThrowsAsync<OperationCanceledException>(() => handler.Written.Task);
    }

    [TestMethod]
    public async Task TryWriteLimitRefusalAsync_NoWriter_Throws()
    {
        var test = new Http2TestStream(Http2TestStream.Get(), isBodyAnnounced: false, TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => test.Stream.TryWriteLimitRefusalAsync(null!));
    }

    private async Task AssertGivenUpNotesAsync(byte[] request, ExchangeLimits limits, string reason, Http2ErrorCode code)
    {
        var connection = new StalledWriteConnection(request, OpeningWrites, peerHalfClosesWhenExhausted: false);
        var handler = new RefusingHandler();
        var serving = new Http2ConnectionServer(handler, Context() with { Limits = limits }, connection).ServeAsync();
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        Assert.IsFalse(await handler.Written.Task);
        Assert.IsNull(Http2TestClient.GoAway(connection.WrittenBytes));
        CollectionAssert.Contains(
            log.Notes.ToArray(),
            $"{reason}; a limit's refusal missed its write deadline and the connection was given up, so no GOAWAY {code} was sent.");
    }

    private async Task AssertEndsAfterOneSecondAsync(Task serving)
    {
        clock.Advance(JustBeforeTheDeadline);
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(Http2ConnectionServer.FarewellWriteDeadline - JustBeforeTheDeadline);

        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
    }

    private Task Serve(IConnection connection, IHttp2StreamHandler handler) =>
        new Http2ConnectionServer(handler, Context(), connection).ServeAsync();

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("http", "127.0.0.1", 18050).WithBoundPort(18050),
        new IPEndPoint(IPAddress.Loopback, 18050),
        new IPEndPoint(IPAddress.Loopback, 50000),
        log,
        clock,
        TestContext.CancellationToken);

    // Refuses every request with a 413 and a body, under the limit refusal's write deadline; a
    // request for /waits only waits until its stream is cut off.
    private sealed class RefusingHandler : IHttp2StreamHandler
    {
        public TaskCompletionSource<bool> Written { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource OtherStreamCutOff { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool SawExchangeCancelled { get; private set; }

        public async Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
        {
            if (stream.Head.Target == "/waits")
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                finally
                {
                    SawExchangeCancelled = stream.IsExchangeCancelled;
                    OtherStreamCutOff.SetResult();
                }
            }

            try
            {
                Written.SetResult(await stream.TryWriteLimitRefusalAsync(() => WriteRefusalAsync(stream)));
            }
            catch (Exception failure)
            {
                Written.SetException(failure);
                throw;
            }
        }

        private static async Task WriteRefusalAsync(Http2RequestStream stream)
        {
            await stream.WriteHeadersAsync([new HpackHeaderField(":status", "413")], endStream: false);
            await stream.WriteDataAsync("too large"u8.ToArray(), endStream: true);
        }
    }
}
