using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// An AMQP 1.0 connection joins <c>MessageBus.PublishingConnections</c> (BL-2309; ADR-0100 decision 3.11),
/// so a later connection's one-shot read - MQTT's <c>SUBSCRIBE</c> waits with
/// <c>WaitForEarlierConnectionsAsync</c> - sees what a pre-settled <c>transfer</c> put on the bus.
/// </summary>
public sealed partial class Amqp1ContainerConnectionTests
{
    [TestMethod]
    public async Task ServeAsync_PreSettledTransfer_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered()
    {
        var bus = new MessageBus.MessageBus(
            new ManualTimeProvider(),
            configuration: new MessageBusConfiguration { Topics = [new DeclaredTopic("news", retain: true)] });
        var connection = new InMemoryConnection(
            [Open(), Begin(), BusFrame(SenderAttach(0, "/topic/news")), BusFrame(new Amqp1Transfer(0) { DeliveryId = 0, DeliveryTag = [1], Settled = true }, Message)],
            peerHalfClosesWhenExhausted: false);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = new Amqp1ContainerConnection(connection, Context(new RecordingExchangeLog(), cancellation.Token), Options(), bus, "alice").ServeAsync();
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
        var read = bus.Connect().Subscribe("news", _ => { }, includeRetained: true);
        Assert.HasCount(1, read.RetainedMessages);
        await cancellation.CancelAsync();
        await serving;
    }

    [TestMethod]
    public async Task ServeAsync_EndedConnection_LeavesSoALaterConnectionsWaitEnds()
    {
        var bus = new MessageBus.MessageBus(new ManualTimeProvider());
        await ServeOnBusAsync(bus, Open());
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
    }
}
