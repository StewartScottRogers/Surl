namespace Surl.Core;

[TestClass]
public sealed class InFlightExchangesTests
{
    [TestMethod]
    public async Task WaitForAllAsync_NoExchangeStarted_CompletesWithoutGivingUp()
    {
        var inFlight = new InFlightExchanges();
        using var giveUp = new CancellationTokenSource();
        using var endLingering = new CancellationTokenSource();

        await inFlight.WaitForAllAsync(TimeSpan.FromSeconds(5), new ManualTimeProvider(), giveUp, endLingering).WaitAsync(Patience.Timeout);

        Assert.IsFalse(giveUp.IsCancellationRequested);
    }

    [TestMethod]
    public async Task WaitForAllAsync_ExchangeWaitingOnAClockThatNeverMoves_GivesUpWhenTheSystemClockRunsOutTheGracePeriod()
    {
        var inFlight = new InFlightExchanges();
        using var giveUp = new CancellationTokenSource();
        using var endLingering = new CancellationTokenSource();
        var neverMoves = new ManualTimeProvider();

        inFlight.Start(() => Task.Delay(Timeout.InfiniteTimeSpan, giveUp.Token).ContinueWith(_ => { }, TaskScheduler.Default));
        await inFlight.WaitForAllAsync(TimeSpan.FromMilliseconds(50), neverMoves, giveUp, endLingering).WaitAsync(Patience.Timeout);

        Assert.IsTrue(giveUp.IsCancellationRequested);
    }

    [TestMethod]
    public async Task WaitForAllAsync_ExchangeThatThrows_StillCountsAsEnded()
    {
        var inFlight = new InFlightExchanges();
        using var giveUp = new CancellationTokenSource();
        using var endLingering = new CancellationTokenSource();
        var waiting = Task.CompletedTask;

        inFlight.Start(() => throw new InvalidOperationException("boom"));
        waiting = inFlight.WaitForAllAsync(TimeSpan.Zero, new ManualTimeProvider(), giveUp, endLingering);

        await waiting.WaitAsync(Patience.Timeout);
        Assert.IsTrue(waiting.IsCompletedSuccessfully);
    }
}
