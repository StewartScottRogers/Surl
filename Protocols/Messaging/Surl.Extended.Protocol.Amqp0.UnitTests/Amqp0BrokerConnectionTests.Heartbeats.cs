using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0ChannelTestBytes;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0TestBytes;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// A heartbeat write that fails (AMQP 0-9-1 section 4.2.7; BL-2201): the connection still ends
/// its consumers and its bus connection.
/// </summary>
public sealed partial class Amqp0BrokerConnectionTests
{
    [TestMethod]
    public async Task ServeAsync_HeartbeatWriteFails_RequeuesTheUnacknowledgedDeliveryAndThrows()
    {
        var bus = NewBus();
        var inner = StayingClient(
            ProtocolHeader, PlainStartOk, TuneOk(0, 0, 10), Open("/"), ChannelOpen(1),
            QueueDeclare(1, "orders"), PublishText(1, string.Empty, "orders", "one"), Consume(1, "orders", "c1"));
        var connection = new UnitTestHeartbeatFailingConnection(inner);
        var delivered = Concat(
            Prefix(), QueueDeclareOk(1, "orders"), ConsumeOk(1, "c1"),
            Deliver(1, "c1", 1, false, string.Empty, "orders"), TextContent(1, "one"));
        var (serving, clock, _) = Serve(NewBroker(bus), connection);

        // The two timers are the next heartbeat's and the next read's silence limit.
        await WaitForAsync(() => inner.WrittenBytes.Length == delivered.Length && clock.PendingTimerCount == 2);
        clock.Advance(TimeSpan.FromSeconds(10));
        await WaitForAsync(() => connection.HeartbeatFailed);
        clock.Advance(TimeSpan.FromSeconds(10));
        var failure = await Assert.ThrowsExactlyAsync<IOException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));

        Assert.AreEqual(UnitTestHeartbeatFailingConnection.FailureMessage, failure.Message);
        CollectionAssert.AreEqual(delivered, inner.WrittenBytes);
        using var observer = bus.Connect();
        var orders = observer.InspectQueue("orders");
        Assert.AreEqual(1, orders.ReadyMessageCount);
        Assert.AreEqual(0, orders.ConsumerCount);
    }
}
