using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Stomp.UnitTests;

/// <summary>
/// The first head clock (ADR-0006 amendment 6; BL-2237): CONNECT has the time
/// <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> gives.
/// </summary>
public sealed partial class StompServerConnectionTests
{
    private static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(30);

    [TestMethod]
    public async Task ServeAsync_FirstHeadClockAlreadyRunning_ClosesAnIncompleteConnectWhenItsTimeLeftHasPassed()
    {
        var clock = new ManualTimeProvider();
        var start = clock.GetTimestamp();
        var alreadySpent = TimeSpan.FromSeconds(12);
        clock.Advance(alreadySpent);
        var log = new RecordingExchangeLog();
        var connection = new UnitTestStompClientConnection();
        var context = Context(clock, log, TestContext.CancellationToken) with { FirstHeadClockStartTimestamp = start };
        var serving = new StompServer(new UnitTestStompAuthenticationPolicy(), NewBus()).ServeAsync(connection, context);
        connection.Send("CONNECT\n");

        clock.Advance(HeadTimeout - alreadySpent - TimeSpan.FromTicks(1));

        Assert.AreEqual(1, clock.PendingTimerCount);
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(TimeSpan.FromTicks(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.AreEqual(string.Empty, connection.Written);
        Assert.IsFalse(connection.IsAborted);
        CollectionAssert.Contains(log.Notes.ToList(), "No CONNECT arrived within the head timeout; closed.");
    }

    [TestMethod]
    public async Task ServeAsync_FirstHeadClockAlreadySpent_ClosesAtOnceWithNoBytes()
    {
        var clock = new ManualTimeProvider();
        var start = clock.GetTimestamp();
        clock.Advance(HeadTimeout);
        var log = new RecordingExchangeLog();
        var connection = new UnitTestStompClientConnection();
        var context = Context(clock, log, TestContext.CancellationToken) with { FirstHeadClockStartTimestamp = start };

        await new StompServer(new UnitTestStompAuthenticationPolicy(), NewBus()).ServeAsync(connection, context)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.AreEqual(string.Empty, connection.Written);
        CollectionAssert.Contains(log.Notes.ToList(), "No CONNECT arrived within the head timeout; closed.");
    }

    [TestMethod]
    public async Task ServeAsync_InfiniteHeadTimeoutWithAFirstHeadClockStart_NeverTimesOutTheConnect()
    {
        var clock = new ManualTimeProvider();
        var start = clock.GetTimestamp();
        clock.Advance(TimeSpan.FromDays(1));
        var log = new RecordingExchangeLog();
        var connection = new UnitTestStompClientConnection();
        var context = Context(clock, log, TestContext.CancellationToken) with
        {
            FirstHeadClockStartTimestamp = start,
            Limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan },
        };
        var serving = new StompServer(new UnitTestStompAuthenticationPolicy(), NewBus()).ServeAsync(connection, context);

        Assert.AreEqual(0, clock.PendingTimerCount);

        clock.Advance(TimeSpan.FromDays(1));
        connection.Send(AliceConnect);
        await WaitUntilAsync(() => connection.Written.Contains('\0', StringComparison.Ordinal));
        connection.Close();
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        StringAssert.StartsWith(connection.Written, "CONNECTED\n", StringComparison.Ordinal);
        CollectionAssert.DoesNotContain(log.Notes.ToList(), "No CONNECT arrived within the head timeout; closed.");
    }
}
