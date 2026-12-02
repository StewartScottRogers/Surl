using Surl.Protocol.Abstractions;
using static Surl.LineProtocol.Wire;

namespace Surl.LineProtocol;

[TestClass]
public sealed class CrlfLineReaderTests
{
    private static readonly TimeSpan HeadTimeout = ExchangeLimits.Default.HeadTimeout;
    private static readonly TimeSpan JustUnderHeadTimeout = HeadTimeout - TimeSpan.FromTicks(1);

    // One millisecond past the longest time a timer can wait, 4294967294 milliseconds.
    private static readonly TimeSpan TooLongForATimer = TimeSpan.FromMilliseconds(uint.MaxValue);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadLineAsync_LinesSplitAtEveryByte_AreReadWholeAndInOrder()
    {
        foreach (var chunks in Splits("EHLO a\r\nNOOP\r\n"))
        {
            using var reader = Reader(Connection(chunks));

            Assert.AreEqual("EHLO a", await ReadTextAsync(reader), string.Join("|", chunks));
            Assert.AreEqual("NOOP", await ReadTextAsync(reader), string.Join("|", chunks));
            Assert.AreEqual(CrlfLineReadOutcome.Closed, (await reader.ReadLineAsync(TestContext.CancellationToken)).Outcome);
        }
    }

    [TestMethod]
    public async Task ReadLineAsync_PipelinedLinesInOneRead_AreEachReturned()
    {
        using var reader = Reader(Connection("MAIL FROM:<a@b>\r\nRCPT TO:<c@d>\r\nDATA\r\n"));

        Assert.AreEqual("MAIL FROM:<a@b>", await ReadTextAsync(reader));
        Assert.AreEqual("RCPT TO:<c@d>", await ReadTextAsync(reader));
        Assert.AreEqual("DATA", await ReadTextAsync(reader));
    }

    [TestMethod]
    [DataRow("A\nB\r\n", "A\nB", DisplayName = "A bare LF is part of the line")]
    [DataRow("A\rB\r\n", "A\rB", DisplayName = "A bare CR is part of the line")]
    [DataRow("A\r\r\n", "A\r", DisplayName = "A CR before CRLF is part of the line")]
    [DataRow("\r\n", "", DisplayName = "An empty line")]
    public async Task ReadLineAsync_OnlyCrlfEndsALine(string input, string expected)
    {
        using var reader = Reader(Connection(input));

        Assert.AreEqual(expected, await ReadTextAsync(reader));
    }

    [TestMethod]
    public async Task ReadLineAsync_BareLfOnly_NeverEndsTheLine()
    {
        using var reader = Reader(Connection("QUIT\n"));

        Assert.AreEqual(CrlfLineReadOutcome.Closed, (await reader.ReadLineAsync(TestContext.CancellationToken)).Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_LineExactlyAtTheLimit_IsRead()
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 6 };
        using var reader = Reader(Connection("NOOP\r\nX"), limits);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
    }

    [TestMethod]
    public async Task ReadLineAsync_LineOneBytePastTheLimit_IsTooLongAndNoBytePastTheLimitIsRead()
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 6 };
        var connection = Connection("NOOPS\r\nNEXT");
        using var reader = Reader(connection, limits);

        var result = await reader.ReadLineAsync(TestContext.CancellationToken);

        Assert.AreEqual(CrlfLineReadOutcome.LineTooLong, result.Outcome);
        Assert.IsNull(result.Line);
        Assert.AreEqual("\nNEXT", await RemainingTextAsync(connection, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ReadLineAsync_SecondLineOverTheLimitBehindAFirstLine_IsTooLong()
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 6 };
        var connection = Connection("NOOP\r\nABCDEFG");
        using var reader = Reader(connection, limits);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
        Assert.AreEqual(CrlfLineReadOutcome.LineTooLong, (await reader.ReadLineAsync(TestContext.CancellationToken)).Outcome);
        Assert.AreEqual("G", await RemainingTextAsync(connection, TestContext.CancellationToken));
    }


    [TestMethod]
    [DataRow("NOOPQR", true, DisplayName = "A line exactly at the limit is read")]
    [DataRow("NOOPQRS", false, DisplayName = "A line one byte past the limit is too long")]
    public async Task ReadLineAsync_LineBufferedBehindACountedRun_IsHeldToTheLimit(string next, bool isRead)
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 8 };
        using var reader = Reader(Connection("A1 {3}\r\nabc" + next + "\r\nX"), limits);
        await reader.ReadLineAsync(TestContext.CancellationToken);
        await reader.ReadCountedRunAsync(3, new MemoryStream(), TestContext.CancellationToken);

        var result = await reader.ReadLineAsync(TestContext.CancellationToken);

        Assert.AreEqual(isRead ? CrlfLineReadOutcome.LineRead : CrlfLineReadOutcome.LineTooLong, result.Outcome);
    }

    [TestMethod]
    [DataRow("NOOPQR", true)]
    [DataRow("NOOPQRS", false)]
    public async Task ReadLineUnderLineClockAsync_LineBufferedBehindACountedRun_IsHeldToTheLimit(string next, bool isRead)
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 8 };
        using var reader = Reader(Connection("A1 {3}\r\nabc" + next + "\r\nX"), limits);
        await reader.ReadLineAsync(TestContext.CancellationToken);
        await reader.ReadCountedRunUnderLineClockAsync(3, new MemoryStream(), TestContext.CancellationToken);

        var result = await reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken);

        Assert.AreEqual(isRead ? CrlfLineReadOutcome.LineRead : CrlfLineReadOutcome.LineTooLong, result.Outcome);
    }

    [TestMethod]
    [DataRow("NOOPQR", true)]
    [DataRow("NOOPQRS", false)]
    public async Task ReadLineAsync_LineBufferedBehindADotStuffedBody_IsHeldToTheLimit(string next, bool isRead)
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 8 };
        using var reader = Reader(Connection("DATA\r\nx\r\n.\r\n" + next + "\r\nX"), limits);
        await reader.ReadLineAsync(TestContext.CancellationToken);
        await reader.ReadDotStuffedBodyAsync(new MemoryStream(), TestContext.CancellationToken);

        var result = await reader.ReadLineAsync(TestContext.CancellationToken);

        Assert.AreEqual(isRead ? CrlfLineReadOutcome.LineRead : CrlfLineReadOutcome.LineTooLong, result.Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_LimitOfZero_ReadsALongLineBufferedBehindACountedRun()
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 0 };
        var longLine = new string('x', 500);
        using var reader = Reader(Connection("A1 {3}\r\nabc" + longLine + "\r\n"), limits);
        await reader.ReadLineAsync(TestContext.CancellationToken);
        await reader.ReadCountedRunAsync(3, new MemoryStream(), TestContext.CancellationToken);

        Assert.AreEqual(longLine, await ReadTextAsync(reader));
    }
    [TestMethod]
    public async Task ReadLineAsync_LimitOfZero_ReadsALineLongerThanTheBuffer()
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 0 };
        var longLine = new string('x', 5000);
        using var reader = Reader(Connection(longLine[..2500], longLine[2500..] + "\r\n"), limits);

        Assert.AreEqual(longLine, await ReadTextAsync(reader));
    }

    [TestMethod]
    public async Task ReadLineAsync_PeerClosesMidLine_IsClosedWithNoPartialLine()
    {
        using var reader = Reader(Connection("NOO"));

        var result = await reader.ReadLineAsync(TestContext.CancellationToken);

        Assert.AreEqual(CrlfLineReadOutcome.Closed, result.Outcome);
        Assert.IsNull(result.Line);
    }

    [TestMethod]
    public async Task ReadLineAsync_FirstLineNotCompleteWithinTheHeadTimeoutFromCreation_TimesOut()
    {
        var clock = new ManualTimeProvider();
        using var reader = Reader(OpenConnection(), clock: clock);

        var reading = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(JustUnderHeadTimeout);
        Assert.IsFalse(reading.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await reading).Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_HeadTimeoutRunsFromCreationNotFromTheCall()
    {
        var clock = new ManualTimeProvider();
        using var reader = Reader(OpenConnection("EHL"), clock: clock);

        clock.Advance(JustUnderHeadTimeout);
        var reading = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        Assert.IsFalse(reading.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await reading).Outcome);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "The next line's first byte arrives in a later read")]
    [DataRow(true, DisplayName = "The next line's first byte arrived behind the previous line")]
    public async Task ReadLineAsync_LaterLine_HeadTimeoutRunsFromItsFirstByte(bool sameRead)
    {
        var clock = new ManualTimeProvider();
        var connection = sameRead ? OpenConnection("NOOP\r\nQU") : OpenConnection("NOOP\r\n", "QU");
        using var reader = Reader(connection, clock: clock);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
        Assert.AreEqual(0, clock.PendingTimerCount);
        var reading = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(JustUnderHeadTimeout);
        Assert.IsFalse(reading.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await reading).Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_WaitBetweenLines_IsNotCutOffByTheHeadTimeout()
    {
        var clock = new ManualTimeProvider();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var reader = Reader(OpenConnection("NOOP\r\n"), clock: clock);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
        var reading = reader.ReadLineAsync(cancellation.Token).AsTask();
        clock.Advance(HeadTimeout * 4);
        Assert.IsFalse(reading.IsCompleted);

        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => reading);
    }

    [TestMethod]
    public async Task ReadLineAsync_InfiniteHeadTimeout_NeverTimesOut()
    {
        var clock = new ManualTimeProvider();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };
        using var reader = Reader(OpenConnection("EHL"), limits, clock);

        var reading = reader.ReadLineAsync(cancellation.Token).AsTask();
        clock.Advance(TimeSpan.FromDays(1));
        Assert.IsFalse(reading.IsCompleted);
        Assert.AreEqual(0, clock.PendingTimerCount);

        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => reading);
    }

    [TestMethod]
    public async Task ReadLineAsync_ExchangeCancelledMidLine_ThrowsRatherThanTimingOut()
    {
        var clock = new ManualTimeProvider();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var reader = Reader(OpenConnection("EHL"), clock: clock);

        var reading = reader.ReadLineAsync(cancellation.Token).AsTask();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => reading);
    }

    [TestMethod]
    public void Dispose_StopsTheHeadTimeoutClock()
    {
        var clock = new ManualTimeProvider();
        var reader = Reader(OpenConnection(), clock: clock);
        Assert.AreEqual(1, clock.PendingTimerCount);

        reader.Dispose();

        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public void Constructor_NullArgument_Throws()
    {
        var connection = Connection();
        var clock = new ManualTimeProvider();

        Assert.ThrowsExactly<ArgumentNullException>(() => new CrlfLineReader(null!, ExchangeLimits.Default, clock));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CrlfLineReader(connection, null!, clock));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CrlfLineReader(connection, ExchangeLimits.Default, null!));
    }

    [TestMethod]
    public async Task DiscardBuffered_AfterStartTls_ThrowsAwayPipelinedBytesAndCountsThem()
    {
        var connection = Connection("STARTTLS\r\nMAIL FROM:<x@y>\r\n", "EHLO after\r\n");
        using var reader = Reader(connection);

        Assert.AreEqual("STARTTLS", await ReadTextAsync(reader));
        Assert.AreEqual(17, reader.DiscardBuffered());
        Assert.AreEqual(0, reader.DiscardBuffered());

        Assert.AreEqual("EHLO after", await ReadTextAsync(reader));
    }

    [TestMethod]
    public async Task ReadCountedRunAsync_TakesBufferedBytesThenReadsTheRest_AndLeavesWhatFollows()
    {
        foreach (var chunks in Splits("A1 APPEND x {5}\r\nHello)\r\n"))
        {
            using var reader = Reader(Connection(chunks));
            var literal = new MemoryStream();

            Assert.AreEqual("A1 APPEND x {5}", await ReadTextAsync(reader));
            Assert.IsTrue(await reader.ReadCountedRunAsync(5, literal, TestContext.CancellationToken));
            Assert.AreEqual("Hello", Text(literal.ToArray()), string.Join("|", chunks));
            Assert.AreEqual(")", await ReadTextAsync(reader));
        }
    }

    [TestMethod]
    public async Task ReadCountedRunAsync_ZeroBytes_ReadsNothing()
    {
        using var reader = Reader(OpenConnection());

        Assert.IsTrue(await reader.ReadCountedRunAsync(0, new MemoryStream(), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ReadCountedRunAsync_PeerClosesFirst_IsFalse()
    {
        using var reader = Reader(Connection("Hel"));

        Assert.IsFalse(await reader.ReadCountedRunAsync(5, new MemoryStream(), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ReadCountedRunAsync_IsNotUnderTheHeadTimeout()
    {
        var clock = new ManualTimeProvider();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var reader = Reader(OpenConnection("Hel"), clock: clock);

        var reading = reader.ReadCountedRunAsync(5, new MemoryStream(), cancellation.Token).AsTask();
        clock.Advance(HeadTimeout * 2);
        Assert.IsFalse(reading.IsCompleted);

        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => reading);
    }

    [TestMethod]
    public async Task ReadCountedRunAsync_BadArguments_Throw()
    {
        using var reader = Reader(Connection());

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => reader.ReadCountedRunAsync(-1, new MemoryStream(), TestContext.CancellationToken).AsTask());
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => reader.ReadCountedRunAsync(1, null!, TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    [DataRow(0.25, DisplayName = "A first-line timeout shorter than the head timeout")]
    [DataRow(4.0, DisplayName = "A first-line timeout longer than the head timeout")]
    public async Task ReadLineAsync_FirstLineNotCompleteWithinTheFirstLineTimeout_TimesOutAtIt(double headTimeouts)
    {
        var clock = new ManualTimeProvider();
        var firstLineTimeout = HeadTimeout * headTimeouts;
        using var reader = ReaderWithFirstLineTimeout(OpenConnection("EHL"), firstLineTimeout, clock);

        var reading = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(firstLineTimeout - TimeSpan.FromTicks(1));
        Assert.IsFalse(reading.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await reading).Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_FirstLineTimeoutWithSplitChunks_RunsFromCreationAndIsNotRestarted()
    {
        var clock = new ManualTimeProvider();
        var firstLineTimeout = HeadTimeout / 4;
        using var reader = ReaderWithFirstLineTimeout(OpenConnection("E", "HL"), firstLineTimeout, clock);

        clock.Advance(firstLineTimeout - TimeSpan.FromTicks(1));
        var reading = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        Assert.IsFalse(reading.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await reading).Outcome);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "The next line's first byte arrives in a later read")]
    [DataRow(true, DisplayName = "The next line's first byte arrived behind the previous line")]
    public async Task ReadLineAsync_LaterLineAfterAShortFirstLineTimeout_HasTheWholeHeadTimeoutFromItsFirstByte(bool sameRead)
    {
        var clock = new ManualTimeProvider();
        var connection = sameRead ? OpenConnection("NOOP\r\nQU") : OpenConnection("NOOP\r\n", "QU");
        using var reader = ReaderWithFirstLineTimeout(connection, HeadTimeout / 4, clock);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
        Assert.AreEqual(0, clock.PendingTimerCount);
        var reading = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(JustUnderHeadTimeout);
        Assert.IsFalse(reading.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await reading).Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_InfiniteFirstLineTimeoutWithAFiniteHeadTimeout_NeverTimesOutTheFirstLine()
    {
        var clock = new ManualTimeProvider();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var reader = ReaderWithFirstLineTimeout(OpenConnection("E", "HL"), Timeout.InfiniteTimeSpan, clock);

        var reading = reader.ReadLineAsync(cancellation.Token).AsTask();
        Assert.AreEqual(0, clock.PendingTimerCount);
        clock.Advance(TimeSpan.FromDays(1));
        Assert.IsFalse(reading.IsCompleted);

        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => reading);
    }

    [TestMethod]
    public async Task ReadLineAsync_SecondLineAfterAnInfiniteFirstLineTimeout_TimesOutAtTheHeadTimeout()
    {
        var clock = new ManualTimeProvider();
        using var reader = ReaderWithFirstLineTimeout(OpenConnection("NOOP\r\n", "QU"), Timeout.InfiniteTimeSpan, clock);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
        var reading = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(JustUnderHeadTimeout);
        Assert.IsFalse(reading.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await reading).Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_SecondLineWithAFiniteFirstLineTimeoutAndAnInfiniteHeadTimeout_NeverTimesOut()
    {
        var clock = new ManualTimeProvider();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };
        using var reader = ReaderWithFirstLineTimeout(OpenConnection("NOOP\r\n", "QU"), HeadTimeout, clock, limits);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
        Assert.AreEqual(0, clock.PendingTimerCount);
        var reading = reader.ReadLineAsync(cancellation.Token).AsTask();
        Assert.AreEqual(0, clock.PendingTimerCount);
        clock.Advance(TimeSpan.FromDays(1));
        Assert.IsFalse(reading.IsCompleted);

        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => reading);
    }

    [TestMethod]
    public async Task ReadLineAsync_FirstLineTimeoutOfZero_TimesOutWithoutReadingAWaitingLine()
    {
        var clock = new ManualTimeProvider();
        var connection = OpenConnection("NOOP\r\n");
        using var reader = ReaderWithFirstLineTimeout(connection, TimeSpan.Zero, clock);

        var result = await reader.ReadLineAsync(TestContext.CancellationToken);

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, result.Outcome);
        Assert.IsNull(result.Line);
        // A zero delay makes an already cancelled source, which never asks the clock for a timer.
        Assert.AreEqual(0, clock.PendingTimerCount);
        var unread = new byte[16];
        var read = await connection.ReadAsync(unread, TestContext.CancellationToken);
        Assert.AreEqual("NOOP\r\n", Text(unread.AsSpan(0, read)));
    }

    [TestMethod]
    public async Task ReadLineAsync_HeadTimeoutTooLongForATimer_MeansNoTimeoutForEveryLine()
    {
        var clock = new ManualTimeProvider();
        var limits = ExchangeLimits.Default with { HeadTimeout = TooLongForATimer };
        using var reader = new CrlfLineReader(OpenConnection("NOOP\r\n", "QU", "IT\r\n"), limits, clock);
        Assert.AreEqual(0, clock.PendingTimerCount);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
        Assert.AreEqual("QUIT", await ReadTextAsync(reader));

        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task ReadLineAsync_FirstLineTimeoutTooLongForATimer_MeansNoTimeoutForTheFirstLine()
    {
        var clock = new ManualTimeProvider();
        using var reader = ReaderWithFirstLineTimeout(OpenConnection("NO", "OP\r\n", "QU"), TooLongForATimer, clock);
        Assert.AreEqual(0, clock.PendingTimerCount);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));

        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task ReadLineAsync_LaterLineUnderAHeadTimeoutTooLongForATimerAfterAFirstLineTimeout_StartsNoTimer()
    {
        var clock = new ManualTimeProvider();
        var limits = ExchangeLimits.Default with { HeadTimeout = TooLongForATimer };
        using var reader = ReaderWithFirstLineTimeout(OpenConnection("NOOP\r\nQU", "IT\r\n"), HeadTimeout, clock, limits);

        Assert.AreEqual("NOOP", await ReadTextAsync(reader));
        Assert.AreEqual("QUIT", await ReadTextAsync(reader));

        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task ReadLineUnderLineClockAsync_FirstLineTimeoutTooLongForATimer_StartsNoTimer()
    {
        var clock = new ManualTimeProvider();
        using var reader = ReaderWithFirstLineTimeout(OpenConnection("NOOP\r\n", "MORE\r\n"), TooLongForATimer, clock);
        Assert.AreEqual("NOOP", await ReadTextAsync(reader));

        var more = await reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken);

        Assert.AreEqual(CrlfLineReadOutcome.LineRead, more.Outcome);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task ReadCountedRunUnderLineClockAsync_HeadTimeoutTooLongForATimer_StartsNoTimer()
    {
        var clock = new ManualTimeProvider();
        var limits = ExchangeLimits.Default with { HeadTimeout = TooLongForATimer };
        using var reader = new CrlfLineReader(OpenConnection("A {4}\r\n", "ABCD"), limits, clock);
        Assert.AreEqual("A {4}", await ReadTextAsync(reader));

        var outcome = await reader.ReadCountedRunUnderLineClockAsync(4, new MemoryStream(), TestContext.CancellationToken);

        Assert.AreEqual(CountedRunReadOutcome.RunRead, outcome);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public void Constructor_FirstLineTimeoutOfExactlyTheLongestTimer_StillStartsATimer()
    {
        var clock = new ManualTimeProvider();
        var longestTimer = TooLongForATimer - TimeSpan.FromMilliseconds(1);

        using var reader = ReaderWithFirstLineTimeout(OpenConnection(), longestTimer, clock);

        Assert.AreEqual(1, clock.PendingTimerCount);
    }

    [TestMethod]
    [DataRow(-1L, DisplayName = "One tick below zero")]
    [DataRow(-2 * TimeSpan.TicksPerMillisecond, DisplayName = "Two milliseconds below zero")]
    public void Constructor_NegativeFirstLineTimeout_Throws(long ticks)
    {
        var connection = Connection();
        var clock = new ManualTimeProvider();

        var thrown = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new CrlfLineReader(connection, ExchangeLimits.Default, clock, TimeSpan.FromTicks(ticks)));

        Assert.AreEqual("firstLineTimeout", thrown.ParamName);
    }

    [TestMethod]
    public void Dispose_WithAFirstLineTimeout_StopsItsClock()
    {
        var clock = new ManualTimeProvider();
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };
        var reader = ReaderWithFirstLineTimeout(OpenConnection(), HeadTimeout, clock, limits);
        Assert.AreEqual(1, clock.PendingTimerCount);

        reader.Dispose();

        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public void Constructor_NullArgumentWithAFirstLineTimeout_Throws()
    {
        var connection = Connection();
        var clock = new ManualTimeProvider();

        Assert.ThrowsExactly<ArgumentNullException>(() => new CrlfLineReader(null!, ExchangeLimits.Default, clock, HeadTimeout));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CrlfLineReader(connection, null!, clock, HeadTimeout));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CrlfLineReader(connection, ExchangeLimits.Default, null!, HeadTimeout));
    }

    private static CrlfLineReader ReaderWithFirstLineTimeout(
        IConnection connection,
        TimeSpan firstLineTimeout,
        TimeProvider clock,
        ExchangeLimits? limits = null) =>
        new(connection, limits ?? ExchangeLimits.Default, clock, firstLineTimeout);

    private async Task<string?> ReadTextAsync(CrlfLineReader reader)
    {
        var result = await reader.ReadLineAsync(TestContext.CancellationToken);

        Assert.AreEqual(CrlfLineReadOutcome.LineRead, result.Outcome);
        return Text(result.Line);
    }
}
