using System.Net;
using Surl.Hpack;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// The one-second write deadline of the close of a connection ended for a limit (ADR-0006,
/// section 5 and amendment 3; ADR-0081, decision 5), timed on the exchange's clock from the
/// violation, against a client that stopped reading.
/// </summary>
[TestClass]
public sealed class Http2LimitCloseDeadlineTests
{
    // The server's SETTINGS and its acknowledgement of the client's.
    private const int OpeningWrites = 2;

    private static readonly TimeSpan JustBeforeTheDeadline = TimeSpan.FromMilliseconds(999);

    private readonly ManualTimeProvider clock = new(new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero));
    private readonly RecordingExchangeLog log = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_HeaderBlockOverTheMessageLimitAndAStalledGoAway_EndsAfterOneSecondWithoutAborting()
    {
        var connection = new StalledWriteConnection(OversizedHeaderBlock(streamId: 1), OpeningWrites);
        var serving = Serve(connection, new WaitingHandler(), ExchangeLimits.Default with { MaxMessageBytes = 64 });
        var goAwayToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        Assert.IsTrue(goAwayToken.IsCancellationRequested);
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.Contains(log.Notes.ToArray(), DeadlineNote("the header block of stream 1 is longer than the 64-byte message limit", Http2ErrorCode.EnhanceYourCalm));
        Assert.IsFalse(log.Notes.Any(note => note.Contains("answered GOAWAY", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_AStalledResponseQueuedAheadOfTheLimitGoAway_EndsAfterOneSecondCuttingTheResponseOff()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(
            Http2TestClient.Settings(),
            client.Get(1),
            client.Get(3, fields: ("x-long", new string('a', 1000))));
        var connection = new StalledWriteConnection(request, OpeningWrites);
        var handler = new RespondingHandler();
        var serving = Serve(connection, handler, ExchangeLimits.Default with { MaxMessageBytes = 200 });
        var responseToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        await handler.Ended.Task.WaitAsync(TestContext.CancellationToken);
        Assert.IsTrue(responseToken.IsCancellationRequested);
        Assert.IsFalse(handler.SawExchangeCancelled);
        Assert.IsNull(Http2TestClient.GoAway(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.Contains(log.Notes.ToArray(), DeadlineNote("the header block of stream 3 is longer than the 200-byte message limit", Http2ErrorCode.EnhanceYourCalm));
    }

    [TestMethod]
    public async Task ServeAsync_ACompletionOfWritesThatTakesNoToken_IsNotWaitedForPastTheDeadline()
    {
        // The GOAWAY is written; only the completion of writes stalls.
        var connection = new StalledWriteConnection(OversizedHeaderBlock(streamId: 1), OpeningWrites + 1, completionIgnoresItsToken: true);
        var serving = Serve(connection, new WaitingHandler(), ExchangeLimits.Default with { MaxMessageBytes = 64 });
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        Assert.IsNotNull(Http2TestClient.GoAway(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
    }

    [TestMethod]
    public async Task ServeAsync_HeaderListOverTheMessageLimitAndAStalledGoAway_EndsAfterOneSecond()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1, fields: [.. Enumerable.Repeat(("accept", "*/*"), 5)]));
        var connection = new StalledWriteConnection(request, OpeningWrites);
        var serving = Serve(connection, new WaitingHandler(), ExchangeLimits.Default with { MaxMessageBytes = 200 });
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        CollectionAssert.Contains(log.Notes.ToArray(), DeadlineNote("the header list of stream 1 is larger than the 200-byte message limit", Http2ErrorCode.EnhanceYourCalm));
    }

    [TestMethod]
    public async Task ServeAsync_AFrameOverTheFrameSizeLimitAndAStalledGoAway_EndsAfterOneSecond()
    {
        var oversized = Http2TestClient.Frame(new Http2DataFrame(1, new byte[Http2FrameReader.DefaultMaxFrameSize + 1], EndStream: false));
        var connection = new StalledWriteConnection(Http2TestClient.Concat(Http2TestClient.Settings(), oversized), OpeningWrites);
        var serving = Serve(connection, new WaitingHandler(), ExchangeLimits.Default);
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        CollectionAssert.Contains(log.Notes.ToArray(), DeadlineNote("a frame of type 0 on stream 1 was malformed: FrameTooLarge", Http2ErrorCode.FrameSizeError));
    }

    // The connection WINDOW_UPDATE of the DATA that overran the stream's window is queued ahead of
    // the GOAWAY, so the same second covers it.
    [TestMethod]
    public async Task ServeAsync_DataPastTheStreamWindowAndAStalledWindowUpdate_EndsAfterOneSecond()
    {
        var client = new Http2TestClient();
        var data = Http2TestClient.Frame(new Http2DataFrame(1, new byte[Http2FrameReader.DefaultMaxFrameSize], EndStream: false));
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1, endStream: false), data, data, data, data);
        var connection = new StalledWriteConnection(request, OpeningWrites + 3);
        var serving = Serve(connection, new WaitingHandler(), ExchangeLimits.Default);
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        CollectionAssert.Contains(log.Notes.ToArray(), DeadlineNote("DATA on stream 1 went past the window the server granted", Http2ErrorCode.FlowControlError));
    }

    [TestMethod]
    public async Task ServeAsync_AHeaderBlockPastTheHeadTimeoutAndAStalledGoAway_EndsOneSecondAfterTheTimeout()
    {
        var unfinished = Http2TestClient.Frame(new Http2HeadersFrame(1, [0x82], EndStream: true, EndHeaders: false, null));
        var connection = new StalledWriteConnection(Http2TestClient.Concat(Http2TestClient.Settings(), unfinished), OpeningWrites, peerHalfClosesWhenExhausted: false);
        var serving = Serve(connection, new WaitingHandler(), ExchangeLimits.Default with { HeadTimeout = TimeSpan.FromSeconds(30) });
        await Http2TestClient.WaitUntilAsync(() => clock.ActiveTimerCount == 1);
        clock.Advance(TimeSpan.FromSeconds(30));
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        CollectionAssert.Contains(log.Notes.ToArray(), DeadlineNote("the header block of stream 1 was not complete within the head timeout", Http2ErrorCode.EnhanceYourCalm));
    }

    // Shutdown while the limit's GOAWAY is stalled: the cancellation takes over, with the
    // farewell GOAWAY's own deadline, and escapes (ADR-0059).
    [TestMethod]
    public async Task ServeAsync_ShutdownWhileTheLimitGoAwayIsStalled_ThrowsAfterTheFarewellDeadline()
    {
        var connection = new StalledWriteConnection(OversizedHeaderBlock(streamId: 1), OpeningWrites);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = Context(ExchangeLimits.Default with { MaxMessageBytes = 64 }) with { CancellationToken = shutdown.Token, ShutdownToken = shutdown.Token };
        var serving = new Http2ConnectionServer(new WaitingHandler(), context, connection).ServeAsync();
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await shutdown.CancelAsync();
        await Http2TestClient.WaitUntilAsync(() =>
        {
            clock.Advance(Http2ConnectionServer.FarewellWriteDeadline);

            return serving.IsCompleted;
        });

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TestContext.CancellationToken));
        Assert.IsFalse(log.Notes.Any(note => note.Contains("the header block of stream 1", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_TheConnectionFailingOnTheLimitGoAway_NotesTheLimitAndThrows()
    {
        var connection = new ResetOnTheGoAwayConnection(OversizedHeaderBlock(streamId: 1));

        await Assert.ThrowsExactlyAsync<IOException>(() => Serve(connection, new WaitingHandler(), ExchangeLimits.Default with { MaxMessageBytes = 64 }));

        CollectionAssert.Contains(
            log.Notes.ToArray(),
            "the header block of stream 1 is longer than the 64-byte message limit; the connection failed before it was closed with GOAWAY EnhanceYourCalm.");
    }

    private static byte[] OversizedHeaderBlock(int streamId) =>
        Http2TestClient.Concat(Http2TestClient.Settings(), new Http2TestClient().Get(streamId, fields: ("x-long", new string('a', 100))));

    private static string DeadlineNote(string reason, Http2ErrorCode code) =>
        $"{reason}; GOAWAY {code} and the completion of writes did not finish within their 1-second write deadline; the connection is closed without waiting for them.";

    private async Task AssertEndsAfterOneSecondAsync(Task serving)
    {
        clock.Advance(JustBeforeTheDeadline);
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(Http2ConnectionServer.FarewellWriteDeadline - JustBeforeTheDeadline);

        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
    }

    private Task Serve(IConnection connection, IHttp2StreamHandler handler, ExchangeLimits limits) =>
        new Http2ConnectionServer(handler, Context(limits), connection).ServeAsync();

    private ExchangeContext Context(ExchangeLimits limits) => new(
        1,
        new ListenUrl("http", "127.0.0.1", 18050).WithBoundPort(18050),
        new IPEndPoint(IPAddress.Loopback, 18050),
        new IPEndPoint(IPAddress.Loopback, 50000),
        log,
        clock,
        TestContext.CancellationToken)
    {
        Limits = limits,
    };

    // Reads nothing and writes nothing: waits until its stream is cut off.
    private sealed class WaitingHandler : IHttp2StreamHandler
    {
        public Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    // The client resets as the server writes its third frame, the GOAWAY.
    private sealed class ResetOnTheGoAwayConnection(byte[] request) : IConnection
    {
        private readonly InMemoryConnection inner = new([request]);
        private int writeCount;

        public EndPoint LocalEndPoint => inner.LocalEndPoint;

        public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

        public TlsSession? TlsSession => null;

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

        public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            ++writeCount <= OpeningWrites ? inner.WriteAsync(bytes, cancellationToken) : throw new IOException("The connection was reset.");

        public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

        public void Abort() => inner.Abort();

        public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    // Answers with a header block, which the stalled connection never takes.
    private sealed class RespondingHandler : IHttp2StreamHandler
    {
        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool SawExchangeCancelled { get; private set; }

        public async Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
        {
            try
            {
                await stream.WriteHeadersAsync([new HpackHeaderField(":status", "200")], endStream: true);
            }
            finally
            {
                SawExchangeCancelled = stream.IsExchangeCancelled;
                Ended.SetResult();
            }
        }
    }
}
