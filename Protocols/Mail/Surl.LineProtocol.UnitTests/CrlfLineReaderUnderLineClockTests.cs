using Surl.Protocol.Abstractions;
using static Surl.LineProtocol.Wire;

namespace Surl.LineProtocol;

/// <summary>
/// <see cref="CrlfLineReader.ReadLineUnderLineClockAsync"/> and
/// <see cref="CrlfLineReader.ReadCountedRunUnderLineClockAsync"/>: reads under the head clock of
/// the line last read by <see cref="CrlfLineReader.ReadLineAsync"/> (ADR-0055, Amendment 3).
/// </summary>
[TestClass]
public sealed class CrlfLineReaderUnderLineClockTests
{
    private static readonly TimeSpan HeadTimeout = ExchangeLimits.Default.HeadTimeout;
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false, DisplayName = "The clock ends while the counted run is awaited")]
    [DataRow(true, DisplayName = "The clock ends while the further line is awaited")]
    public async Task UnderLineClockReads_LineRunAndFurtherLine_ShareOneClockFromTheFirstLinesFirstByte(bool runArrives)
    {
        var clock = new ManualTimeProvider();
        var connection = new HandFedConnection();
        using var reader = Reader(connection, clock: clock);
        await ReadFirstLineAsync(reader, connection, "A1 LOGIN {5}\r\n");

        // A later line, so its clock starts at its first byte and not at the reader's creation.
        var commandLine = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(HeadTimeout * 3);
        await FeedAsync(connection, "A2 LOGIN");
        clock.Advance(HeadTimeout / 4);
        connection.Feed(" {5}\r\n");
        await AssertLineAsync("A2 LOGIN {5}", commandLine);

        var literal = new MemoryStream();
        var run = reader.ReadCountedRunUnderLineClockAsync(5, literal, TestContext.CancellationToken).AsTask();
        clock.Advance(HeadTimeout / 4);
        await FeedAsync(connection, "ali");

        if (!runArrives)
        {
            await AssertStillWaitingThenAdvanceToTheEndAsync(clock, run, HeadTimeout / 2);
            Assert.AreEqual(CountedRunReadOutcome.HeadTimedOut, await run);
            Assert.AreEqual("ali", Text(literal.ToArray()));

            return;
        }

        connection.Feed("ce");
        Assert.AreEqual(CountedRunReadOutcome.RunRead, await run);
        Assert.AreEqual("alice", Text(literal.ToArray()));

        var further = reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(HeadTimeout / 4);
        await FeedAsync(connection, " secr");
        await AssertStillWaitingThenAdvanceToTheEndAsync(clock, further, HeadTimeout / 4);

        var result = await further;
        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, result.Outcome);
        Assert.IsNull(result.Line);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    [DataRow(0.25, false, DisplayName = "Shorter than the head timeout, ending while the run is awaited")]
    [DataRow(0.25, true, DisplayName = "Shorter than the head timeout, ending while the further line is awaited")]
    [DataRow(4.0, false, DisplayName = "Longer than the head timeout, ending while the run is awaited")]
    [DataRow(4.0, true, DisplayName = "Longer than the head timeout, ending while the further line is awaited")]
    public async Task UnderLineClockReads_AfterAFirstLineWithItsOwnTimeout_TimeOutAtItFromTheReadersCreation(
        double headTimeouts,
        bool runArrives)
    {
        var clock = new ManualTimeProvider();
        var firstLineTimeout = HeadTimeout * headTimeouts;
        var quarter = firstLineTimeout / 4;
        var connection = new HandFedConnection();
        using var reader = new CrlfLineReader(connection, ExchangeLimits.Default, clock, firstLineTimeout);

        clock.Advance(quarter);
        await ReadFirstLineAsync(reader, connection, "A1 LOGIN {5}\r\n");

        var run = reader.ReadCountedRunUnderLineClockAsync(5, new MemoryStream(), TestContext.CancellationToken).AsTask();
        clock.Advance(quarter);
        await FeedAsync(connection, "ali");

        if (!runArrives)
        {
            await AssertStillWaitingThenAdvanceToTheEndAsync(clock, run, quarter * 2);
            Assert.AreEqual(CountedRunReadOutcome.HeadTimedOut, await run);

            return;
        }

        connection.Feed("ce");
        Assert.AreEqual(CountedRunReadOutcome.RunRead, await run);

        var further = reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(quarter);
        await FeedAsync(connection, " secr");
        await AssertStillWaitingThenAdvanceToTheEndAsync(clock, further, quarter);

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await further).Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_AfterReadsUnderTheLineClock_StartsANewClockWithTheWholeHeadTimeoutFromItsFirstByte()
    {
        var clock = new ManualTimeProvider();
        var connection = new HandFedConnection();
        using var reader = Reader(connection, clock: clock);
        await ReadFirstLineAsync(reader, connection, "A1 LOGIN {5}\r\n");
        var run = reader.ReadCountedRunUnderLineClockAsync(5, new MemoryStream(), TestContext.CancellationToken).AsTask();
        connection.Feed("alice");
        Assert.AreEqual(CountedRunReadOutcome.RunRead, await run);
        var further = reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken).AsTask();
        connection.Feed(" secret\r\n");
        await AssertLineAsync(" secret", further);
        Assert.AreEqual(0, clock.PendingTimerCount);

        var next = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(HeadTimeout * 4);
        Assert.IsFalse(next.IsCompleted);
        Assert.AreEqual(0, clock.PendingTimerCount);
        await FeedAsync(connection, "A2");
        await AssertStillWaitingThenAdvanceToTheEndAsync(clock, next, HeadTimeout);

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await next).Outcome);
    }

    [TestMethod]
    public async Task ReadLineAsync_AfterReadsUnderTheLineClock_MovesTheLineClockToTheNewLine()
    {
        var clock = new ManualTimeProvider();
        var connection = new HandFedConnection();
        using var reader = Reader(connection, clock: clock);
        await ReadFirstLineAsync(reader, connection, "A1 NOOP\r\n");
        clock.Advance(HeadTimeout * 2);

        var second = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        connection.Feed("A2 LOGIN {5}\r\n");
        await AssertLineAsync("A2 LOGIN {5}", second);
        var run = reader.ReadCountedRunUnderLineClockAsync(5, new MemoryStream(), TestContext.CancellationToken).AsTask();
        await AssertStillWaitingThenAdvanceToTheEndAsync(clock, run, HeadTimeout);

        Assert.AreEqual(CountedRunReadOutcome.HeadTimedOut, await run);
    }

    [TestMethod]
    public async Task ReadLineUnderLineClockAsync_BytesBufferedBehindTheLine_AreReturnedAfterTheClockHasEnded()
    {
        var clock = new ManualTimeProvider();
        using var reader = Reader(OpenConnection("A1 LOGIN {5}\r\nalice {0}\r\n\r\n"), clock: clock);
        Assert.AreEqual("A1 LOGIN {5}", Text((await reader.ReadLineAsync(TestContext.CancellationToken)).Line));
        clock.Advance(HeadTimeout * 2);
        var literal = new MemoryStream();

        var run = await reader.ReadCountedRunUnderLineClockAsync(5, literal, TestContext.CancellationToken);
        var further = await reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken);
        var emptyRun = await reader.ReadCountedRunUnderLineClockAsync(0, literal, TestContext.CancellationToken);
        var last = await reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken);

        Assert.AreEqual(CountedRunReadOutcome.RunRead, run);
        Assert.AreEqual("alice", Text(literal.ToArray()));
        Assert.AreEqual(" {0}", Text(further.Line));
        Assert.AreEqual(CountedRunReadOutcome.RunRead, emptyRun);
        Assert.AreEqual(string.Empty, Text(last.Line));
    }

    [TestMethod]
    public async Task ReadCountedRunUnderLineClockAsync_ClockEndedWithPartOfTheRunBuffered_CopiesItAndTimesOutWithoutReadingMore()
    {
        var clock = new ManualTimeProvider();
        var connection = OpenConnection("A1 LOGIN {5}\r\nali", "ce");
        using var reader = Reader(connection, clock: clock);
        await reader.ReadLineAsync(TestContext.CancellationToken);
        clock.Advance(HeadTimeout);
        var literal = new MemoryStream();

        var run = await reader.ReadCountedRunUnderLineClockAsync(5, literal, TestContext.CancellationToken);

        Assert.AreEqual(CountedRunReadOutcome.HeadTimedOut, run);
        Assert.AreEqual("ali", Text(literal.ToArray()));
        var unread = new byte[16];
        var read = await connection.ReadAsync(unread, TestContext.CancellationToken);
        Assert.AreEqual("ce", Text(unread.AsSpan(0, read)));
    }

    [TestMethod]
    public async Task ReadLineUnderLineClockAsync_ClockEndedWithNothingBuffered_TimesOutAtOnce()
    {
        var clock = new ManualTimeProvider();
        using var reader = Reader(OpenConnection("A1 NOOP\r\n"), clock: clock);
        await reader.ReadLineAsync(TestContext.CancellationToken);
        clock.Advance(HeadTimeout * 2);

        var result = await reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken);

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, result.Outcome);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task UnderLineClockReads_InfiniteHeadTimeout_NeverTimeOut()
    {
        var clock = new ManualTimeProvider();
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };
        var connection = new HandFedConnection();
        using var reader = Reader(connection, limits, clock);
        await ReadFirstLineAsync(reader, connection, "A1 LOGIN {5}\r\n");

        var run = reader.ReadCountedRunUnderLineClockAsync(5, new MemoryStream(), TestContext.CancellationToken).AsTask();
        Assert.AreEqual(0, clock.PendingTimerCount);
        clock.Advance(TimeSpan.FromDays(1));
        Assert.IsFalse(run.IsCompleted);
        connection.Feed("alice");
        Assert.AreEqual(CountedRunReadOutcome.RunRead, await run);

        var further = reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken).AsTask();
        Assert.AreEqual(0, clock.PendingTimerCount);
        clock.Advance(TimeSpan.FromDays(1));
        Assert.IsFalse(further.IsCompleted);
        connection.Feed(" secret\r\n");
        await AssertLineAsync(" secret", further);
    }

    [TestMethod]
    public async Task ReadLineUnderLineClockAsync_InfiniteFirstLineTimeoutWithAFiniteHeadTimeout_NeverTimesOut()
    {
        var clock = new ManualTimeProvider();
        var connection = new HandFedConnection();
        using var reader = new CrlfLineReader(connection, ExchangeLimits.Default, clock, Timeout.InfiniteTimeSpan);
        await ReadFirstLineAsync(reader, connection, "A1 LOGIN {5}\r\n");

        var further = reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken).AsTask();
        await FeedAsync(connection, " sec");
        Assert.AreEqual(0, clock.PendingTimerCount);
        clock.Advance(TimeSpan.FromDays(1));
        Assert.IsFalse(further.IsCompleted);
        connection.Feed("ret\r\n");

        await AssertLineAsync(" secret", further);
    }

    [TestMethod]
    public async Task ReadLineUnderLineClockAsync_AfterASaslContinuation_IsUnderThatLinesClock()
    {
        var clock = new ManualTimeProvider();
        var connection = new HandFedConnection();
        using var reader = Reader(connection, clock: clock);
        var continuation = reader.ReadSaslContinuationAsync(TestContext.CancellationToken).AsTask();
        clock.Advance(HeadTimeout / 2);
        connection.Feed("*\r\n");
        Assert.AreEqual(SaslContinuationOutcome.Cancelled, (await continuation).Outcome);

        var further = reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken).AsTask();
        await AssertStillWaitingThenAdvanceToTheEndAsync(clock, further, HeadTimeout / 2);

        Assert.AreEqual(CrlfLineReadOutcome.HeadTimedOut, (await further).Outcome);
    }

    [TestMethod]
    public async Task UnderLineClockReads_PeerClosesFirst_AreClosed()
    {
        using var runReader = Reader(Connection("A1 LOGIN {5}\r\nali"));
        using var lineReader = Reader(Connection("A1 NOOP\r\nA2"));
        await runReader.ReadLineAsync(TestContext.CancellationToken);
        await lineReader.ReadLineAsync(TestContext.CancellationToken);

        var run = await runReader.ReadCountedRunUnderLineClockAsync(5, new MemoryStream(), TestContext.CancellationToken);
        var line = await lineReader.ReadLineUnderLineClockAsync(TestContext.CancellationToken);

        Assert.AreEqual(CountedRunReadOutcome.Closed, run);
        Assert.AreEqual(CrlfLineReadOutcome.Closed, line.Outcome);
        Assert.IsNull(line.Line);
    }

    [TestMethod]
    public async Task ReadLineUnderLineClockAsync_LineOneBytePastTheLimit_IsTooLongAndNoBytePastTheLimitIsRead()
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 6 };
        var connection = Connection("NOOP\r\n", "NOOPS\r\nNEXT");
        using var reader = Reader(connection, limits);
        await reader.ReadLineAsync(TestContext.CancellationToken);

        var result = await reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken);

        Assert.AreEqual(CrlfLineReadOutcome.LineTooLong, result.Outcome);
        Assert.AreEqual("\nNEXT", await RemainingTextAsync(connection, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task UnderLineClockReads_ExchangeCancelled_ThrowRatherThanTimingOut()
    {
        var clock = new ManualTimeProvider();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var runReader = Reader(OpenConnection("A1 LOGIN {5}\r\n"), clock: clock);
        using var lineReader = Reader(OpenConnection("A1 NOOP\r\n"), clock: clock);
        await runReader.ReadLineAsync(TestContext.CancellationToken);
        await lineReader.ReadLineAsync(TestContext.CancellationToken);

        var run = runReader.ReadCountedRunUnderLineClockAsync(5, new MemoryStream(), cancellation.Token).AsTask();
        var line = lineReader.ReadLineUnderLineClockAsync(cancellation.Token).AsTask();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => run);
        await Assert.ThrowsAsync<OperationCanceledException>(() => line);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task UnderLineClockReads_BeforeAnyLine_Throw()
    {
        using var reader = Reader(OpenConnection());

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => reader.ReadLineUnderLineClockAsync(TestContext.CancellationToken).AsTask());
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => reader.ReadCountedRunUnderLineClockAsync(1, new MemoryStream(), TestContext.CancellationToken).AsTask());
    }

    [TestMethod]
    public async Task ReadCountedRunUnderLineClockAsync_BadArguments_Throw()
    {
        using var reader = Reader(Connection("NOOP\r\n"));
        await reader.ReadLineAsync(TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => reader.ReadCountedRunUnderLineClockAsync(-1, new MemoryStream(), TestContext.CancellationToken).AsTask());
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => reader.ReadCountedRunUnderLineClockAsync(1, null!, TestContext.CancellationToken).AsTask());
    }

    private async Task ReadFirstLineAsync(CrlfLineReader reader, HandFedConnection connection, string line)
    {
        var reading = reader.ReadLineAsync(TestContext.CancellationToken).AsTask();
        connection.Feed(line);

        await AssertLineAsync(line[..^2], reading);
    }

    // Feeds part of what is awaited, then waits until the reader has taken it and asks for more.
    private async Task FeedAsync(HandFedConnection connection, string part)
    {
        connection.Feed(part);

        await connection.WaitForReadAsync(TestContext.CancellationToken);
    }

    private static async Task AssertLineAsync(string expected, Task<CrlfLineReadResult> reading)
    {
        var result = await reading;

        Assert.AreEqual(CrlfLineReadOutcome.LineRead, result.Outcome);
        Assert.AreEqual(expected, Text(result.Line));
    }

    // Shows the read still open one tick before its clock ends, then ends the clock.
    private static async Task AssertStillWaitingThenAdvanceToTheEndAsync(ManualTimeProvider clock, Task reading, TimeSpan timeLeft)
    {
        clock.Advance(timeLeft - Tick);
        Assert.IsFalse(reading.IsCompleted);
        clock.Advance(Tick);

        await reading;
    }
}
