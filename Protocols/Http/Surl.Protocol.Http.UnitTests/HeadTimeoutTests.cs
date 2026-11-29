using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

[TestClass]
public sealed class HeadTimeoutTests
{
    private static readonly TimeSpan HeadTimeout = ExchangeLimits.Default.HeadTimeout;

    // How much of the first head clock has run before the server sees the connection.
    private static readonly TimeSpan Elapsed = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan OneTick = TimeSpan.FromTicks(1);

    public TestContext TestContext { get; set; } = null!;

    // A context whose first head clock started `elapsed` ago on `clock`, which is moved on by it.
    private ExchangeContext ContextWithElapsedFirstHeadClock(IExchangeLog log, ManualTimeProvider clock, TimeSpan elapsed)
    {
        var start = clock.GetTimestamp();
        clock.Advance(elapsed);

        return Context(log, clock, TestContext.CancellationToken) with { FirstHeadClockStartTimestamp = start };
    }

    [TestMethod]
    public async Task PartialHead_AfterHeadTimeout_Answers408AndCloses()
    {
        var clock = new ManualTimeProvider(Now - HeadTimeout);
        var connection = new InMemoryConnection([Ascii("GET /file.txt HTTP/1.1\r\nHost:")], peerHalfClosesWhenExhausted: false);
        var log = new RecordingExchangeLog();
        var serving = Server().ServeAsync(connection, Context(log, clock, TestContext.CancellationToken));

        await WaitForTimersAsync(clock, 1);
        clock.Advance(HeadTimeout - TimeSpan.FromSeconds(1));
        Assert.IsFalse(serving.IsCompleted, "One second of the head timeout is left.");
        clock.Advance(TimeSpan.FromSeconds(1));
        await AdvanceUntilCompletedAfterTimersAsync(clock, serving, timersBeforeTheDrain: 3);

        CollectionAssert.AreEqual(RecordedResponse("head-timeout-408"), connection.WrittenBytes);
        Assert.IsTrue(connection.WritesCompleted);
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual("No request head was read: HeadTimedOut; answered 408 and closed.", log.Notes[0]);
        Assert.AreEqual("Stopped draining the unread request bytes at the 1-second drain limit.", log.Notes[1]);
    }

    [TestMethod]
    public async Task NoBytes_AfterHeadTimeout_ClosesWithNoBytes()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var log = new RecordingExchangeLog();
        var serving = Server().ServeAsync(connection, Context(log, clock, TestContext.CancellationToken));

        await WaitForTimersAsync(clock, 1);
        clock.Advance(HeadTimeout);
        await serving;

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.AreEqual(new[] { "No request head was read: HeadTimedOutBeforeAnyByte; closed with no bytes." }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task KeptAliveConnection_IdleBeforeTheNextHead_IsNotCutOffByTheHeadTimeout()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([RecordedFixture.ReadRequestBytes("get-file")], peerHalfClosesWhenExhausted: false);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = Server().ServeAsync(connection, Context(new RecordingExchangeLog(), clock, exchange.Token));

        CollectionAssert.AreEqual(RecordedResponse("get-file"), connection.WrittenBytes, "The first request was answered.");
        Assert.AreEqual(0, clock.ActiveTimerCount, "No head timer runs while the connection waits for the next head.");
        clock.Advance(TimeSpan.FromHours(1));
        Assert.IsFalse(serving.IsCompleted);

        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        CollectionAssert.AreEqual(RecordedResponse("get-file"), connection.WrittenBytes);
    }

    [TestMethod]
    public async Task KeptAliveConnection_NextHeadIsTimedFromItsFirstByte()
    {
        var clock = new ManualTimeProvider(Now - HeadTimeout);
        var connection = new InMemoryConnection(
            [RecordedFixture.ReadRequestBytes("get-file"), Ascii("GET /file.txt")],
            peerHalfClosesWhenExhausted: false);
        var serving = Server().ServeAsync(connection, Context(new RecordingExchangeLog(), clock, TestContext.CancellationToken));

        Assert.AreEqual(1, clock.ActiveTimerCount, "The second head's first bytes started its timer.");
        var timersBeforeTheDrain = clock.CreatedTimerCount + 1;
        clock.Advance(HeadTimeout);
        await AdvanceUntilCompletedAfterTimersAsync(clock, serving, timersBeforeTheDrain);

        var recorded408 = RecordedResponse("head-timeout-408");
        CollectionAssert.AreEqual(recorded408, connection.WrittenBytes[^recorded408.Length..]);
    }

    [TestMethod]
    public async Task ExchangeCancelledDuringAHead_ThrowsInsteadOfAnswering408()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([Ascii("GET /")], peerHalfClosesWhenExhausted: false);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = Server().ServeAsync(connection, Context(new RecordingExchangeLog(), clock, exchange.Token));

        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsEmpty(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task IncompletePreface_WithAFirstHeadClockAlreadyRunning_ClosesWithNoBytesWhenItsTimeLeftRunsOut()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([Ascii("PRI * HTTP")], peerHalfClosesWhenExhausted: false);
        var log = new RecordingExchangeLog();
        var context = ContextWithElapsedFirstHeadClock(log, clock, Elapsed);
        var serving = Server().ServeAsync(connection, context);

        await WaitForTimersAsync(clock, 1);
        clock.Advance(HeadTimeout - Elapsed - OneTick);
        Assert.AreEqual(0, clock.FiredTimerCount, "One tick of the first head clock is left.");
        clock.Advance(OneTick);
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.AreEqual(
            new[] { "The 10 bytes read are the start of the HTTP/2 connection preface, which was not complete within the head timeout; closed with no bytes." },
            log.Notes.ToArray());
    }

    [TestMethod]
    public async Task PrefaceLikeBytesThenAnIncompleteHttp1Head_ShareTheFirstHeadTimeLeft_AndAreAnswered408()
    {
        var betweenParts = TimeSpan.FromSeconds(5);
        var clock = new ManualTimeProvider(Now - HeadTimeout);
        var script = new InMemoryConnection([Ascii("P"), Ascii("UT /file.txt HTTP/1.1\r\nHost:")], peerHalfClosesWhenExhausted: false);
        var connection = new ClockAdvancingConnection(script, clock, betweenParts);
        var log = new RecordingExchangeLog();
        var context = ContextWithElapsedFirstHeadClock(log, clock, Elapsed);
        var serving = Server().ServeAsync(connection, context);

        clock.Advance(HeadTimeout - Elapsed - betweenParts - OneTick);
        Assert.AreEqual(0, clock.FiredTimerCount, "One tick of the first head clock is left.");
        clock.Advance(OneTick);
        await AdvanceUntilCompletedAfterTimersAsync(clock, serving, timersBeforeTheDrain: 3);

        CollectionAssert.AreEqual(RecordedResponse("head-timeout-408"), script.WrittenBytes);
        Assert.IsTrue(script.WritesCompleted);
        Assert.IsFalse(script.Aborted);
        Assert.AreEqual("No request head was read: HeadTimedOut; answered 408 and closed.", log.Notes[0]);
    }

    [TestMethod]
    public async Task KeptAliveConnection_WithAFirstHeadClockAlreadyRunning_GivesTheNextHeadTheWholeHeadTimeout()
    {
        var clock = new ManualTimeProvider(Now - HeadTimeout - Elapsed);
        var connection = new InMemoryConnection(
            [RecordedFixture.ReadRequestBytes("get-file"), Ascii("GET /file.txt")],
            peerHalfClosesWhenExhausted: false);
        var context = ContextWithElapsedFirstHeadClock(new RecordingExchangeLog(), clock, Elapsed);
        var serving = Server().ServeAsync(connection, context);

        var timersBeforeTheDrain = clock.CreatedTimerCount + 1;
        clock.Advance(HeadTimeout - OneTick);
        Assert.AreEqual(0, clock.FiredTimerCount, "One tick of the second head's own head timeout is left.");
        clock.Advance(OneTick);
        await AdvanceUntilCompletedAfterTimersAsync(clock, serving, timersBeforeTheDrain);

        var recorded408 = RecordedResponse("head-timeout-408");
        CollectionAssert.AreEqual(recorded408, connection.WrittenBytes[^recorded408.Length..]);
    }

    [TestMethod]
    [DataRow("PRI * HTTP")]
    [DataRow("GET /")]
    public async Task InfiniteHeadTimeout_WithAFirstHeadClockAlreadyRunning_NeverFires(string partialHead)
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([Ascii(partialHead)], peerHalfClosesWhenExhausted: false);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };
        var start = clock.GetTimestamp();
        clock.Advance(Elapsed);
        var context = Context(new RecordingExchangeLog(), clock, exchange.Token, limits) with { FirstHeadClockStartTimestamp = start };
        var serving = Server().ServeAsync(connection, context);

        clock.Advance(TimeSpan.FromDays(400));
        Assert.AreEqual(0, clock.FiredTimerCount);
        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsEmpty(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task FirstHeadClockAlreadyRunOut_ClosesAtOnceWithNoBytes()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([Ascii("GET /file.txt")], peerHalfClosesWhenExhausted: false);
        var log = new RecordingExchangeLog();
        var context = ContextWithElapsedFirstHeadClock(log, clock, HeadTimeout);

        await Server().ServeAsync(connection, context).WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsEmpty(connection.WrittenBytes);
        CollectionAssert.AreEqual(new[] { "No request head was read: HeadTimedOutBeforeAnyByte; closed with no bytes." }, log.Notes.ToArray());
    }

    [TestMethod]
    [DataRow(-1.0)]
    [DataRow(365.0)]
    public async Task InfiniteOrLongerThanATimerCanWaitHeadTimeout_NeverCutsAHeadOff(double days)
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new InMemoryConnection([Ascii("GET /")], peerHalfClosesWhenExhausted: false);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var limits = ExchangeLimits.Default with { HeadTimeout = days < 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromDays(days) };
        var serving = Server().ServeAsync(connection, Context(new RecordingExchangeLog(), clock, exchange.Token, limits));

        clock.Advance(TimeSpan.FromDays(400));
        Assert.IsFalse(serving.IsCompleted);
        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.IsEmpty(connection.WrittenBytes);
    }
}
