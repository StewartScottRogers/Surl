using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// The exchange log of a connection error that is no limit: it always gives the reason and the
/// code, and says <c>GOAWAY</c> was answered only once it was sent.
/// </summary>
[TestClass]
public sealed class Http2ConnectionErrorNoteTests
{
    // The server's SETTINGS and its acknowledgement of the client's.
    private const int OpeningWrites = 2;

    private const string Reason = "HEADERS on stream 2: a client opens odd-numbered streams";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ConnectionErrorOnALiveConnection_NotesTheAnswerOnceGoAwayIsSentAndWritesCompleted()
    {
        var connection = new InMemoryConnection([EvenStreamRequest()]);
        var sentAtTheNote = false;
        var log = new UnitTestCallbackExchangeLog(note =>
        {
            if (note.StartsWith(Reason, StringComparison.Ordinal))
            {
                sentAtTheNote = Http2TestClient.GoAway(connection.WrittenBytes) is not null && connection.WritesCompleted;
            }
        });

        await Server(connection, log, TestContext.CancellationToken).ServeAsync();

        Assert.IsTrue(sentAtTheNote);
        CollectionAssert.Contains(log.Notes, $"{Reason}; answered GOAWAY ProtocolError and closed.");
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionFailingOnTheGoAway_NotesTheReasonAndNoAnswer()
    {
        var connection = new ResetOnTheGoAwayConnection(EvenStreamRequest(), OpeningWrites);
        var log = new UnitTestCallbackExchangeLog(_ => { });

        await Assert.ThrowsExactlyAsync<IOException>(() => Server(connection, log, TestContext.CancellationToken).ServeAsync());

        CollectionAssert.Contains(log.Notes, $"{Reason}; the connection failed before it was closed with GOAWAY ProtocolError.");
        Assert.IsFalse(log.Notes.Any(note => note.Contains("answered GOAWAY", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownWhileTheGoAwayIsStalled_NotesTheReasonAndOnlyTheFarewellAnswer()
    {
        var connection = new StalledWriteConnection(EvenStreamRequest(), OpeningWrites);
        var log = new UnitTestCallbackExchangeLog(_ => { });
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 27, 0, 0, 0, TimeSpan.Zero));
        var serving = Server(connection, log, shutdown.Token, clock).ServeAsync();
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await shutdown.CancelAsync();
        await Http2TestClient.WaitUntilAsync(() =>
        {
            clock.Advance(Http2ConnectionServer.FarewellWriteDeadline);

            return serving.IsCompleted;
        });

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TestContext.CancellationToken));
        CollectionAssert.Contains(log.Notes, $"{Reason}; the exchange was cancelled before it was closed with GOAWAY ProtocolError.");
        Assert.IsFalse(log.Notes.Any(note => note.Contains("answered GOAWAY", StringComparison.Ordinal)));
    }

    // A client may open only odd-numbered streams (RFC 9113 section 5.1.1): no limit, so no write deadline.
    private static byte[] EvenStreamRequest() =>
        Http2TestClient.Concat(Http2TestClient.Settings(), new Http2TestClient().Get(2));

    private static Http2ConnectionServer Server(IConnection connection, IExchangeLog log, CancellationToken cancellationToken, TimeProvider? clock = null)
    {
        var context = new ExchangeContext(
            1,
            new ListenUrl("http", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            clock ?? TimeProvider.System,
            cancellationToken)
        {
            ShutdownToken = cancellationToken,
        };
        return new Http2ConnectionServer(new UnusedHandler(), context, connection);
    }

    private sealed class UnusedHandler : IHttp2StreamHandler
    {
        public Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The request must not reach the handler.");
    }

    private sealed class UnitTestCallbackExchangeLog(Action<string> noted) : IExchangeLog
    {
        private readonly List<string> notes = [];

        public string[] Notes => [.. notes];

        public void BytesReceived(ReadOnlySpan<byte> bytes)
        {
        }

        public void BytesSent(ReadOnlySpan<byte> bytes)
        {
        }

        public void Note(string text)
        {
            notes.Add(text);
            noted(text);
        }
    }
}
