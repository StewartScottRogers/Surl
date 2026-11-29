using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using static Surl.Protocol.Ws.ClientFrames;
using static Surl.Protocol.Ws.WsServerHarness;

namespace Surl.Protocol.Ws;

/// <summary>
/// The one-second write deadline of the <c>CLOSE</c> <c>1009</c> a client frame or message past
/// <c>--max-message</c> is answered (ADR-0006 section 5 and amendment 3).
/// </summary>
[TestClass]
public sealed class WsMessageTooBigDeadlineTests
{
    private const string DeadlinePassedNote =
        "The CLOSE 1009 and the completion of writes did not finish within their 1-second write deadline; the connection is closed without waiting for them.";

    private const string MessageTooBigClose = "\x88\x02\x03\xF1";

    // The head timeout's timer, then the write deadline's: a linger would create a third.
    private const int TimersCreatedByTheDeadline = 2;

    private static readonly ExchangeLimits Limits = ExchangeLimits.Default with { MaxMessageBytes = 100 };

    private static readonly TimeSpan JustBeforeTheDeadline = TimeSpan.FromMilliseconds(999);

    private static readonly TimeSpan TheRestOfTheDeadline = TimeSpan.FromMilliseconds(1);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false, DisplayName = "frame past --max-message")]
    [DataRow(true, DisplayName = "reassembled message past --max-message")]
    public async Task Close1009_NeverWritten_IsGivenUpAfterOneSecond_WithNoAbortAndNoLinger(bool reassembled)
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new ControlledClientConnection(writesBeforeStalling: 1);
        var log = new RecordingExchangeLog();
        var serving = Serve(connection, echoesMessages: true, clock, log);
        SendTooBig(connection, reassembled);

        await AssertGivenUpAtTheDeadlineAsync(clock, connection, serving, writesStarted: 2);

        Assert.AreEqual(Recorded101Head, Latin1(connection.WrittenBytes));
        Assert.IsFalse(connection.WritesCompleted);
        Assert.AreEqual(DeadlinePassedNote, log.Notes[^1]);
    }

    [TestMethod]
    public async Task CompletionOfWrites_ThatNeverEndsAndTakesNoToken_IsGivenUpAfterOneSecond()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new ControlledClientConnection(writesBeforeStalling: 2) { CompletingWritesHangs = true };
        var log = new RecordingExchangeLog();
        var serving = Serve(connection, echoesMessages: true, clock, log);
        SendTooBig(connection, reassembled: false);

        await AssertGivenUpAtTheDeadlineAsync(clock, connection, serving, writesStarted: 2);

        Assert.AreEqual(Recorded101Head + MessageTooBigClose, Latin1(connection.WrittenBytes));
        Assert.AreEqual(DeadlinePassedNote, log.Notes[^1]);
    }

    [TestMethod]
    public async Task Close1009_WrittenJustInTime_IsFollowedByTheLingeringClose()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new ControlledClientConnection(writesBeforeStalling: 1);
        var log = new RecordingExchangeLog();
        var serving = Serve(connection, echoesMessages: true, clock, log);
        SendTooBig(connection, reassembled: false);
        await WaitForDeadlineAsync(clock);
        await WaitUntilAsync(() => connection.WritesStarted == 2);

        clock.Advance(JustBeforeTheDeadline);
        connection.ResumeReading();
        await WaitUntilAsync(() => clock.CreatedTimerCount == TimersCreatedByTheDeadline + 1);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(WebSocketLingeringClose.MaxLingerTime);
        await WithinTimeout(serving);

        Assert.IsTrue(connection.WritesCompleted);
        Assert.AreEqual(Recorded101Head + MessageTooBigClose, Latin1(connection.WrittenBytes));
        Assert.DoesNotContain(DeadlinePassedNote, log.Notes);
    }

    [TestMethod]
    public async Task Shutdown_WhileTheClose1009IsWritten_EndsTheExchange()
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new ControlledClientConnection(writesBeforeStalling: 1);
        var log = new RecordingExchangeLog();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = Context(log, clock, exchange.Token, Limits) with { ShutdownToken = exchange.Token };
        var serving = Server(StandardFileSystem(), echoesMessages: true).ServeAsync(connection, context);
        connection.Send(RecordedFixture.ReadRequestBytes("upgrade-101"));
        SendTooBig(connection, reassembled: false);
        await WaitForDeadlineAsync(clock);

        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => WithinTimeout(serving));
        Assert.DoesNotContain(DeadlinePassedNote, log.Notes);
    }

    // The 1009 is decided: no second close follows it, whatever cancels the exchange for a limit.
    [TestMethod]
    [DataRow(true, DisplayName = "the CLOSE stalled")]
    public async Task LimitCancellation_WhileTheClose1009IsDue_GivesItUp_WithNo1001(bool echoesMessages)
    {
        var clock = new ManualTimeProvider(Now);
        var connection = new ControlledClientConnection(writesBeforeStalling: 1);
        var log = new RecordingExchangeLog();
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        connection.Send(RecordedFixture.ReadRequestBytes("upgrade-101"));
        var serving = Server(StandardFileSystem(), echoesMessages).ServeAsync(connection, Context(log, clock, exchange.Token, Limits));
        SendTooBig(connection, reassembled: false);
        await WaitForDeadlineAsync(clock);
        await WaitUntilAsync(() => connection.WritesStarted == 2);

        await exchange.CancelAsync();
        await WithinTimeout(serving);

        Assert.AreEqual(2, connection.WritesStarted);
        Assert.AreEqual(TimersCreatedByTheDeadline, clock.CreatedTimerCount);
        Assert.IsFalse(connection.Aborted);
        Assert.Contains(
            "The CLOSE 1009 and the completion of writes did not finish before the exchange reached its idle timeout or maximum duration; the connection is closed without waiting for them.",
            log.Notes);
    }

    // Serves the recorded upgrade request; the client's later frames are the test's to send.
    private Task Serve(ControlledClientConnection connection, bool echoesMessages, ManualTimeProvider clock, RecordingExchangeLog log)
    {
        connection.Send(RecordedFixture.ReadRequestBytes("upgrade-101"));

        return Server(StandardFileSystem(), echoesMessages).ServeAsync(connection, Context(log, clock, TestContext.CancellationToken, Limits));
    }

    // One frame whose header alone is past the limit, or two fragments that are past it together.
    private static void SendTooBig(ControlledClientConnection connection, bool reassembled)
    {
        if (reassembled)
        {
            var sixty = new string('x', 60);
            connection.Send(Masked(0x01, sixty));
            connection.Send(Masked(0x80, sixty));
        }
        else
        {
            connection.Send([0x82, 0xFF, 0, 0, 0, 0, 0, 0x20, 0, 0, 1, 2, 3, 4]);
        }
    }

    private static async Task AssertGivenUpAtTheDeadlineAsync(ManualTimeProvider clock, ControlledClientConnection connection, Task serving, int writesStarted)
    {
        await WaitForDeadlineAsync(clock);
        await WaitUntilAsync(() => connection.WritesStarted == writesStarted);

        clock.Advance(JustBeforeTheDeadline);
        Assert.AreEqual(1, clock.ActiveTimerCount);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TheRestOfTheDeadline);
        await WithinTimeout(serving);

        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual(TimersCreatedByTheDeadline, clock.CreatedTimerCount);
    }

    // Until the write deadline's timer is the one timer left, the head timeout's being disposed.
    private static async Task WaitForDeadlineAsync(ManualTimeProvider clock)
    {
        await WaitUntilAsync(() => clock.CreatedTimerCount == TimersCreatedByTheDeadline);
        await WaitForTimersAsync(clock, 1);
    }
}
