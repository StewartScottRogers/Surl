using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A connected exchange the engine cancels for a limit, <c>--idle-timeout</c> or
/// <c>--max-time</c>: closed with no bytes, the Will published (BL-2168; ADR-0093 decision 8).
/// </summary>
public sealed partial class Mqtt5BrokerTests
{
    private const string ClosedForALimitNote = "The exchange was cancelled for a limit; closed with no bytes.";

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledForALimit_WritesNothingAfterConnackAndPublishesTheWill()
    {
        var log = new RecordingExchangeLog();
        var published = PublishedBy(out var state);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new Mqtt5TestPipeConnection();
        var serving = Broker(state).ServeAsync(connection, Context(new ManualTimeProvider(), limit.Token, log: log));
        connection.Send(Connect("c", will: Will()));
        CollectionAssert.AreEqual(ConnackSuccess, await connection.ReadPacketAsync(TestContext.CancellationToken));

        await limit.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));
        Assert.IsEmpty(connection.UnreadServerBytes());
        Assert.AreEqual("w", published.Single().Topic);
        Assert.IsFalse(state.IsConnected("c"));
        Assert.Contains(ClosedForALimitNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_MessagePublishedAfterALimitCancelledTheExchangeButBeforeTheReadEnds_IsNotSent()
    {
        var published = PublishedBy(out var state);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new Mqtt5SlowToCancelReadConnection();
        var serving = Broker(state).ServeAsync(connection, Context(new ManualTimeProvider(), limit.Token));
        connection.Client.Send(Connect("c", will: Will()));
        CollectionAssert.AreEqual(ConnackSuccess, await connection.Client.ReadPacketAsync(TestContext.CancellationToken));
        connection.Client.Send(Subscribe(1, ("t", 0)));
        _ = await connection.Client.ReadPacketAsync(TestContext.CancellationToken);

        await limit.CancelAsync();
        state.Bus.Publish(new BusMessage("t", "hi"u8.ToArray()));
        connection.EndTheCancelledRead();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));
        Assert.IsEmpty(connection.Client.UnreadServerBytes());
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
    }

    [TestMethod]
    public async Task ServeAsync_LimitWithADeliveryThatNeverCompletes_GivesUpOnItAfterOneSecondAndWritesNothing()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var published = PublishedBy(out var state, clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new Mqtt5StuckDeliveryConnection();
        var serving = Broker(state).ServeAsync(connection, Context(clock, limit.Token, log: log));
        connection.Client.Send(Connect("c", will: Will()));
        CollectionAssert.AreEqual(ConnackSuccess, await connection.Client.ReadPacketAsync(TestContext.CancellationToken));
        connection.Client.Send(Subscribe(1, ("t", 0)));
        _ = await connection.Client.ReadPacketAsync(TestContext.CancellationToken);
        state.Bus.Publish(new BusMessage("t", "hi"u8.ToArray()));
        await connection.DeliveryStarted.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        await limit.CancelAsync();
        await WaitForFarewellDeadlineTimerAsync(clock);

        var failure = await CaptureAsync(AssertEndsAfterOneSecondAsync(serving, clock));

        Assert.IsInstanceOfType<OperationCanceledException>(failure);
        Assert.IsFalse(connection.Aborted);
        Assert.IsEmpty(connection.Client.UnreadServerBytes());
        Assert.Contains("A delivery in progress did not stop within 1 second; the connection is closed without waiting for it.", log.Notes);
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
        Assert.IsFalse(state.IsConnected("c"));
    }
}
