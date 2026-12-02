using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// <see cref="GrpcProtocolServer"/>'s HTTP/2 preface read against the connection's first head clock
/// (ADR-0006, Amendment 6), on a clock the test advances.
/// </summary>
[TestClass]
public sealed class GrpcProtocolServerFirstHeadClockTests
{
    private const string TimedOutNote = "The HTTP/2 connection preface was not complete within the head timeout; closed with no bytes.";

    private static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan OneTick = TimeSpan.FromTicks(1);
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);
    private static readonly ReadOnlyMemory<byte> PartOfThePreface = "PRI * HTTP/2.0\r\n"u8.ToArray();

    private readonly ManuallyAdvancedTimeProvider clock = new();
    private readonly RecordingExchangeLog log = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_PrefaceIncompleteWhenTheStartedClockRunsOut_ClosesWithNoBytesAndNotesIt()
    {
        var age = TimeSpan.FromSeconds(10);
        var start = clock.GetTimestamp();
        clock.Advance(age);
        var connection = StalledAfter(PartOfThePreface);

        var serving = Serve(connection, Context(HeadTimeout, start, TestContext.CancellationToken));
        clock.Advance(HeadTimeout - age - OneTick);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(OneTick);
        await serving.WaitAsync(Guard, TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.AreEqual(new[] { TimedOutNote }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_NoTimeLeftWhenServingStarts_ClosesWithNoBytes()
    {
        var start = clock.GetTimestamp();
        clock.Advance(HeadTimeout);
        var connection = StalledAfter(PartOfThePreface);

        await Serve(connection, Context(HeadTimeout, start, TestContext.CancellationToken)).WaitAsync(Guard, TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        CollectionAssert.AreEqual(new[] { TimedOutNote }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_NoClockStart_ClosesAWholeHeadTimeoutAfterServingStarts()
    {
        clock.Advance(HeadTimeout * 2);
        var connection = StalledAfter(PartOfThePreface);

        var serving = Serve(connection, Context(HeadTimeout, null, TestContext.CancellationToken));
        clock.Advance(HeadTimeout - OneTick);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(OneTick);
        await serving.WaitAsync(Guard, TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        CollectionAssert.AreEqual(new[] { TimedOutNote }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_HalfClosedBeforeTheWholePrefaceWithinTheClock_AnswersGoAwayProtocolError()
    {
        var start = clock.GetTimestamp();
        var connection = new InMemoryConnection([PartOfThePreface]);

        await Serve(connection, Context(HeadTimeout, start, TestContext.CancellationToken)).WaitAsync(Guard, TestContext.CancellationToken);

        byte[] goAway = [0, 0, 8, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1];
        CollectionAssert.AreEqual(goAway, connection.WrittenBytes);
        Assert.IsTrue(connection.WritesCompleted);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_PrefaceCompleteWithinTheClock_OutlivesTheClock()
    {
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        byte[] bytes = [.. Surl.Http2.Http2ConnectionPreface.Preface, .. GrpcHttp2TestFrames.Start];
        var connection = StalledAfter(bytes);

        var serving = Serve(connection, Context(HeadTimeout, clock.GetTimestamp(), exchange.Token));
        clock.Advance(HeadTimeout * 2);

        Assert.IsFalse(serving.IsCompleted);
        CollectionAssert.DoesNotContain(log.Notes.ToArray(), TimedOutNote);
        await CancelAndWaitAsync(exchange, serving);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "An infinite head timeout")]
    [DataRow(true, DisplayName = "A head timeout longer than a timer can wait")]
    public async Task ServeAsync_HeadTimeoutWithNoTimerToStart_NeverFiresAndTheExchangeCancellationStillEndsIt(bool isLongerThanATimerCanWait)
    {
        var headTimeout = isLongerThanATimerCanWait ? TimeSpan.MaxValue : Timeout.InfiniteTimeSpan;
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = StalledAfter(PartOfThePreface);

        var serving = Serve(connection, Context(headTimeout, clock.GetTimestamp(), exchange.Token));
        clock.Advance(TimeSpan.FromDays(1000));
        Assert.IsFalse(serving.IsCompleted);
        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(Guard, TestContext.CancellationToken));
        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsEmpty(log.Notes);
    }

    private static InMemoryConnection StalledAfter(ReadOnlyMemory<byte> bytes) =>
        new([bytes], peerHalfClosesWhenExhausted: false);

    private static Task Serve(IConnection connection, ExchangeContext context) =>
        new GrpcProtocolServer(new AnonymousAuthenticationPolicy()).ServeAsync(connection, context);

    // How the HTTP/2 connection ends a cancelled exchange is Surl.Http2's to test; this only ends it.
    private async Task CancelAndWaitAsync(CancellationTokenSource exchange, Task serving)
    {
        await exchange.CancelAsync();
        await serving.WaitAsync(Guard, TestContext.CancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        Assert.IsTrue(serving.IsCompleted);
    }

    private ExchangeContext Context(TimeSpan headTimeout, long? firstHeadClockStartTimestamp, CancellationToken cancellationToken) => new(
        1,
        new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
        new IPEndPoint(IPAddress.Loopback, 80),
        new IPEndPoint(IPAddress.Loopback, 50000),
        log,
        clock,
        cancellationToken)
    {
        Limits = ExchangeLimits.Default with { HeadTimeout = headTimeout },
        FirstHeadClockStartTimestamp = firstHeadClockStartTimestamp,
    };
}
