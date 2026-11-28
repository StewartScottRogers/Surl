using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Stomp.UnitTests;

/// <summary>
/// The write deadline of every ERROR the broker closes for at a limit (ADR-0006 section 5 and
/// amendment 3; BL-2141): a client that stops reading holds the connection for one second of the
/// exchange's clock, and the connection is then closed without an abort and without lingering.
/// </summary>
public sealed partial class StompServerConnectionTests
{
    private const string DeadlineMissed = "The ERROR and the end of writes missed the one-second write deadline; closed without lingering.";

    private static readonly TimeSpan JustShortOfTheDeadline = TimeSpan.FromMilliseconds(999);

    [TestMethod]
    public void ErrorWriteDeadline_IsOneSecond() =>
        Assert.AreEqual(TimeSpan.FromSeconds(1), StompServerOptions.ErrorWriteDeadline);

    [TestMethod]
    public async Task ServeAsync_ViolationBeforeConnectedNeverTaken_IsClosedAfterOneSecondWithoutAbort()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new UnitTestStompClientConnection { HoldsWritesAfter = 0 };
        var serving = new StompServer(new UnitTestStompAuthenticationPolicy(), NewBus()).ServeAsync(connection, Context(clock, log));
        connection.Send("FLY\n\n\0");
        await WaitUntilAsync(() => log.Notes.Count == 1 && clock.PendingTimerCount == 1);

        clock.Advance(JustShortOfTheDeadline);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsFalse(connection.IsAborted);
        Assert.AreEqual(string.Empty, connection.Written);
        CollectionAssert.Contains(log.Notes.ToList(), DeadlineMissed);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task ServeAsync_ErrorTakenButWritesNeverCompleted_IsClosedAfterOneSecondWithoutLingering()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new UnitTestStompClientConnection { HoldsCompleteWrites = true };
        var serving = new StompServer(new UnitTestStompAuthenticationPolicy(), NewBus()).ServeAsync(connection, Context(clock, log));
        connection.Send("FLY\n\n\0");
        await WaitUntilAsync(() => connection.Written.Length > 0 && clock.PendingTimerCount == 1);

        clock.Advance(JustShortOfTheDeadline);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsFalse(connection.IsAborted);
        Assert.AreEqual("ERROR\nmessage:Not connected\n\n\0", connection.Written);
        CollectionAssert.Contains(log.Notes.ToList(), DeadlineMissed);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task ServeAsync_CancelledWhileWritingAnError_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new UnitTestStompClientConnection { HoldsWritesAfter = 0 };
        var serving = new StompServer(new UnitTestStompAuthenticationPolicy(), NewBus()).ServeAsync(connection, Context(clock, log, cancellation.Token));
        connection.Send("FLY\n\n\0");
        await WaitUntilAsync(() => log.Notes.Count == 1 && clock.PendingTimerCount == 1);

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));
    }

    // The RECEIPT ahead of the ERROR is never taken, so the second covers it too.
    [TestMethod]
    public async Task FrameTooLargeAfterConnected_BehindAWriteNeverTaken_IsClosedAfterOneSecondWithoutAbort()
    {
        var clock = new ManualTimeProvider();
        var limits = new ExchangeLimits(TimeSpan.FromSeconds(30), 102400, 8192, maxMessageBytes: 4, 104857600);
        var session = await StompTestSession.StartAsync(NewBus(), clock, limits: limits, holdWritesAfter: 1);
        session.Send("BEGIN\ntransaction:t\nreceipt:b\n\n\0SEND\ndestination:/topic/a\ncontent-length:5\n\nhello\0");
        await session.WaitUntilAsync(() => session.Log.Notes.Any(note => note.Contains("'Frame too large'", StringComparison.Ordinal)) && clock.PendingTimerCount == 1);

        clock.Advance(JustShortOfTheDeadline);
        Assert.IsFalse(session.Serving.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await session.EndAsync();

        Assert.IsFalse(session.Connection.IsAborted);
        Assert.IsFalse(session.Connection.AreWritesCompleted);
        Assert.AreEqual(string.Empty, session.Answers);
        CollectionAssert.Contains(session.Log.Notes.ToList(), DeadlineMissed);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }

    [TestMethod]
    public async Task Delivery_PastThePendingBoundWithAnErrorNeverTaken_IsClosedAfterOneSecondWithoutAbort()
    {
        var clock = new ManualTimeProvider();
        var bus = NewBus();
        var options = new StompServerOptions { PendingBytesLimit = 64 };
        var session = await StompTestSession.StartAsync(bus, clock, options, holdWritesAfter: 2);
        await session.SendAndWaitForReceiptAsync("SUBSCRIBE\nid:s\ndestination:/topic/big\nreceipt:s\n\n\0", "s");
        bus.Publish(new BusMessage("big", new byte[100]));
        await session.WaitUntilAsync(() => session.Log.Notes.Any(note => note.StartsWith("More than 64 bytes", StringComparison.Ordinal)) && clock.PendingTimerCount == 1);

        clock.Advance(JustShortOfTheDeadline);
        Assert.IsFalse(session.Serving.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await session.EndAsync();

        Assert.IsFalse(session.Connection.IsAborted);
        Assert.IsFalse(session.Connection.AreWritesCompleted);
        Assert.AreEqual("RECEIPT\nreceipt-id:s\n\n\0", session.Answers);
        CollectionAssert.Contains(session.Log.Notes.ToList(), DeadlineMissed);
        Assert.AreEqual(0, clock.PendingTimerCount);
    }
}
