using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

// The first head clock over the HTTP/2 preface of DNS over HTTPS (ADR-0006, Amendment 6).
public sealed partial class DnsConnectionRoutingProtocolServerTests
{
    private const string Preface = "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n";

    private static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);

    private static InMemoryConnection SilentAfter(string sent) =>
        new([Encoding.ASCII.GetBytes(sent)], peerHalfClosesWhenExhausted: false, initialTlsSession: Session("h2"));

    private ExchangeContext TimedContext(ManualTimeProvider clock, RecordingExchangeLog log, TimeSpan headTimeout, long? start, CancellationToken cancellationToken)
    {
        var limits = ExchangeLimits.Default;
        return ContextFor(DnsOverHttps) with
        {
            Log = log,
            TimeProvider = clock,
            CancellationToken = cancellationToken,
            Limits = new ExchangeLimits(headTimeout, limits.MaxRequestHeadBytes, limits.MaxLineBytes, limits.MaxMessageBytes, limits.MaxUploadBytes),
            FirstHeadClockStartTimestamp = start,
        };
    }

    private Task Serve(InMemoryConnection connection, ExchangeContext context) =>
        Server(new RecordingConnectionServer()).ServeAsync(connection, context);

    [TestMethod]
    [DataRow("")]
    [DataRow("PRI * HTTP/2.0\r\n")]
    public async Task ServeAsync_DnsOverHttpsWithAnOldStartAndAnIncompletePreface_ClosesWithNoBytesWhenTheTimeLeftRunsOut(string sent)
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var start = clock.GetTimestamp();
        var elapsed = TimeSpan.FromSeconds(10);
        clock.Advance(elapsed);
        await using var connection = SilentAfter(sent);

        var serving = Serve(connection, TimedContext(clock, log, HeadTimeout, start, TestContext.CancellationToken));
        clock.Advance(HeadTimeout - elapsed - Tick);

        Assert.IsFalse(serving.IsCompleted);
        Assert.IsEmpty(log.Notes);

        clock.Advance(Tick);
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.AreEqual(
            $"The HTTP/2 connection preface was not complete within the head timeout ({sent.Length} bytes read); closed with no bytes.",
            log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_DnsOverHttpsWithNoTimeLeft_ClosesWithNoBytesAtOnce()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var start = clock.GetTimestamp();
        clock.Advance(HeadTimeout);
        await using var connection = SilentAfter(Preface);

        await Serve(connection, TimedContext(clock, log, HeadTimeout, start, TestContext.CancellationToken)).WaitAsync(TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        StringAssert.Contains(log.Notes.Single(), "head timeout (0 bytes read)");
    }

    [TestMethod]
    [DataRow("PRI * HTTP/2.0\r\n")]
    [DataRow("GET / HTTP/1.1\r\n\r\n")]
    public async Task ServeAsync_DnsOverHttpsWithH2HalfClosedBeforeThePreface_WritesNothingAndNotesNoHeadTimeout(string sent)
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        await using var connection = new InMemoryConnection([Encoding.ASCII.GetBytes(sent)], initialTlsSession: Session("h2"));

        await Serve(connection, TimedContext(clock, log, HeadTimeout, clock.GetTimestamp(), TestContext.CancellationToken));

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_DnsOverHttpsWithNoStart_GivesThePrefaceTheWholeHeadTimeout()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var context = TimedContext(clock, log, HeadTimeout, start: null, TestContext.CancellationToken);
        clock.Advance(TimeSpan.FromHours(1));
        await using var connection = SilentAfter("PRI");

        var serving = Serve(connection, context);
        clock.Advance(HeadTimeout - Tick);

        Assert.IsFalse(serving.IsCompleted);
        Assert.IsEmpty(log.Notes);

        clock.Advance(Tick);
        await serving.WaitAsync(TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        StringAssert.Contains(log.Notes.Single(), "head timeout (3 bytes read)");
    }

    [TestMethod]
    [DataRow(true, DisplayName = "An infinite head timeout")]
    [DataRow(false, DisplayName = "A head timeout longer than a timer can wait")]
    public async Task ServeAsync_DnsOverHttpsWithNoTimerForTheHeadTimeout_WaitsUntilTheExchangeIsCancelled(bool infinite)
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        await using var connection = SilentAfter("PRI");
        var headTimeout = infinite ? Timeout.InfiniteTimeSpan : TimeSpan.MaxValue;

        var serving = Serve(connection, TimedContext(clock, log, headTimeout, clock.GetTimestamp(), exchange.Token));
        clock.Advance(TimeSpan.FromDays(365));

        Assert.IsFalse(serving.IsCompleted);

        await exchange.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_DnsOverHttpsWithACompletePreface_IsNotCutOffByTheFirstHeadClock()
    {
        var clock = new ManualTimeProvider();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        await using var connection = SilentAfter(Preface);

        var serving = Serve(connection, TimedContext(clock, new RecordingExchangeLog(), HeadTimeout, clock.GetTimestamp(), exchange.Token));
        clock.Advance(HeadTimeout + HeadTimeout);

        Assert.IsFalse(serving.IsCompleted);
        Assert.AreEqual(4, connection.WrittenBytes[3]);

        // The HTTP/2 server ends a cancelled exchange by returning.
        await exchange.CancelAsync();
        await serving.WaitAsync(TestContext.CancellationToken);
    }
}
