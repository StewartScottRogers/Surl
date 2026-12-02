using System.Text;
using Surl.MessageBus;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0ChannelTestBytes;
using static Surl.Extended.Protocol.Amqp0.UnitTests.Amqp0TestBytes;

namespace Surl.Extended.Protocol.Amqp0.UnitTests;

/// <summary>
/// An AMQP 0-9-1 connection joins <c>MessageBus.PublishingConnections</c> (BL-2308; ADR-0100 decision 3.11),
/// so a later connection's one-shot read - MQTT's <c>SUBSCRIBE</c> waits with
/// <c>WaitForEarlierConnectionsAsync</c> - sees what a <c>basic.publish</c> without publisher confirms put on the bus.
/// </summary>
public sealed partial class Amqp0BrokerConnectionTests
{
    [TestMethod]
    public async Task Serve_PublishWithoutConfirms_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered()
    {
        var bus = new MessageBus.MessageBus(
            new ManualTimeProvider(),
            configuration: new MessageBusConfiguration { Topics = [new DeclaredTopic("news", retain: true)] });
        var client = StayingClient(
            ProtocolHeader, PlainStartOk, DefaultTuneOk, Open("/"), ChannelOpen(1), PublishText(1, "amq.topic", "news", "hello"));
        _ = Serve(NewBroker(bus), client);
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
        var read = bus.Connect().Subscribe("news", _ => { }, includeRetained: true);
        Assert.HasCount(1, read.RetainedMessages);
        Assert.AreEqual("hello", Encoding.UTF8.GetString(read.RetainedMessages[0].Payload.Span));
    }

    [TestMethod]
    public async Task Serve_EndedConnection_LeavesSoALaterConnectionsWaitEnds()
    {
        var bus = new MessageBus.MessageBus(new ManualTimeProvider());
        await ServeAsync(NewBroker(bus), PublishText(1, "amq.topic", "news", "a"));
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
    }
}
