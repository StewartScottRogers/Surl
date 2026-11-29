using Surl.Protocol.Abstractions;
using static Surl.Http2.Http2TestClient;
using static Surl.Protocol.Http.HttpServerHarness;
using Http2StalledWriteConnection = Surl.Http2.StalledWriteConnection;

namespace Surl.Protocol.Http;

/// <summary>
/// The one-second write deadline of a limit's refusal on an HTTP/2 stream (ADR-0006, section 5 and
/// amendment 7), timed on the exchange's clock, against a client that stopped reading or grants no
/// flow-control window.
/// </summary>
[TestClass]
public sealed class Http2RefusalWriteDeadlineTests
{
    // The server's SETTINGS and its acknowledgement of the client's.
    private const int OpeningWrites = 2;

    private const string MissedNote = "Stream 1: the 413 was not written within its 1-second write deadline; the connection is closed without it.";

    private static readonly TimeSpan JustBeforeTheDeadline = TimeSpan.FromMilliseconds(999);

    private static readonly ExchangeLimits TwoByteUploads = ExchangeLimits.Default with { MaxUploadBytes = 2 };

    private readonly ManualTimeProvider clock = new(Now);
    private readonly RecordingExchangeLog log = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_A413ThatCannotBeWritten_EndsTheExchangeAfterOneSecondWithoutAborting()
    {
        var client = new Http2TestClient();
        var request = Concat(Start(), client.Get(1, "/file.txt", false, ("content-length", "5")));
        var connection = new Http2StalledWriteConnection(request, OpeningWrites, peerHalfClosesWhenExhausted: false);
        var serving = Serve(connection, TestContext.CancellationToken);
        var refusalToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        Assert.IsTrue(refusalToken.IsCancellationRequested);
        AssertClosedWithoutAnotherByte(connection);
        Assert.IsEmpty(Responses(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_AChunkedBodyPastTheLimitAndAStalled413_EndsTheExchangeAfterOneSecond()
    {
        var client = new Http2TestClient();
        var request = Concat(Start(), client.Get(1, "/file.txt", false), Data(1, "abc", false));
        // The third write replenishes the connection's window for the DATA.
        var connection = new Http2StalledWriteConnection(request, OpeningWrites + 1, peerHalfClosesWhenExhausted: false);
        var serving = Serve(connection, TestContext.CancellationToken);
        await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving);

        AssertClosedWithoutAnotherByte(connection);
    }

    [TestMethod]
    public async Task ServeAsync_A413WhoseDataTheClientsWindowNeverLetsOut_EndsTheExchangeAfterOneSecondWithoutAborting()
    {
        var client = new Http2TestClient();
        var request = Concat(
            Start(new Http2Setting(Http2SettingIdentifier.InitialWindowSize, 0)),
            client.Get(1, "/file.txt", false, ("content-length", "5")));
        // Every write completes; only the window holds the DATA back.
        var connection = new Http2StalledWriteConnection(request, int.MaxValue, peerHalfClosesWhenExhausted: false);
        var serving = Serve(connection, TestContext.CancellationToken);
        await WaitUntilAsync(() => Responses(connection.WrittenBytes).ContainsKey(1));

        await AssertEndsAfterOneSecondAsync(serving);

        AssertClosedWithoutAnotherByte(connection);
        var response = Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("413", response.Status);
        Assert.AreEqual(string.Empty, response.BodyText);
        Assert.IsNull(response.ResetCode);
        Assert.IsFalse(connection.Stalled.IsCompleted, "Neither a write nor the completion of writes was attempted and held.");
    }

    [TestMethod]
    public async Task ServeAsync_AStalled405WhichIsNoLimitsRefusal_HasNoWriteDeadline()
    {
        var client = new Http2TestClient();
        var request = Concat(Start(), client.Headers(1, RequestFields("DELETE", "/file.txt"), endStream: true));
        var connection = new Http2StalledWriteConnection(request, OpeningWrites, peerHalfClosesWhenExhausted: false);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = Serve(connection, exchange.Token);
        var refusalToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.IsFalse(refusalToken.IsCancellationRequested);
        Assert.IsFalse(serving.IsCompleted);
        // A cancelled exchange that is no shutdown ends normally, after the farewell's own deadline.
        await exchange.CancelAsync();
        await WaitUntilAsync(() =>
        {
            clock.Advance(Http2ConnectionServer.FarewellWriteDeadline);

            return serving.IsCompleted;
        });
        await serving;
        Assert.IsFalse(log.Notes.Contains(MissedNote));
    }

    private static void AssertClosedWithoutAnotherByte(Http2StalledWriteConnection connection)
    {
        Assert.IsNull(GoAway(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
    }

    private Task Serve(IConnection connection, CancellationToken cancellationToken) =>
        Server().ServeAsync(connection, Context(log, clock, cancellationToken, TwoByteUploads));

    private async Task AssertEndsAfterOneSecondAsync(Task serving)
    {
        clock.Advance(JustBeforeTheDeadline);
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(Http2ConnectionServer.FarewellWriteDeadline - JustBeforeTheDeadline);

        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        CollectionAssert.Contains(log.Notes.ToArray(), MissedNote);
    }
}
