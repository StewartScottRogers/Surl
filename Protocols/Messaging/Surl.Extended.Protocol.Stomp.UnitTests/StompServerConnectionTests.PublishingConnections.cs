using Surl.MessageBus;

namespace Surl.Extended.Protocol.Stomp.UnitTests;

/// <summary>
/// A STOMP connection joins <c>MessageBus.PublishingConnections</c> (BL-2307; ADR-0100 decision 3.11), so
/// a later connection's one-shot read - MQTT's <c>SUBSCRIBE</c> waits with
/// <c>WaitForEarlierConnectionsAsync</c> - sees what a <c>SEND</c> without a <c>receipt</c> header put on the bus.
/// </summary>
public sealed partial class StompServerConnectionTests
{
    [TestMethod]
    public async Task Send_WithoutReceipt_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered()
    {
        var bus = new Surl.MessageBus.MessageBus(
            TimeProvider.System,
            configuration: new MessageBusConfiguration { Topics = [new DeclaredTopic("news", retain: true)] });
        var publisher = await StompTestSession.StartAsync(bus);
        publisher.Send("SEND\ndestination:/topic/news\n\nhello\0");
        await WaitUntilRetainedAsync(bus, "news");
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
        var read = bus.Connect().Subscribe("news", _ => { }, includeRetained: true);
        Assert.HasCount(1, read.RetainedMessages);
        Assert.AreEqual("hello", System.Text.Encoding.UTF8.GetString(read.RetainedMessages[0].Payload.Span));
        await publisher.CloseAsync();
    }

    [TestMethod]
    public async Task ServeAsync_ClosedConnection_LeavesSoALaterConnectionsWaitEnds()
    {
        var bus = NewBus();
        var publisher = await StompTestSession.StartAsync(bus);
        publisher.Send("SEND\ndestination:/topic/news\n\na\0");
        await publisher.CloseAsync();
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
    }

    // Nothing orders a client's bytes against a later connection (ADR-0100 decision 3.11): wait for the
    // condition itself - the frame's message retained on the bus - never for a wall-clock delay.
    private async Task WaitUntilRetainedAsync(Surl.MessageBus.MessageBus bus, string topic)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (bus.Connect().Subscribe(topic, _ => { }, includeRetained: true).RetainedMessages.Count == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, timeout.Token);
        }
    }
}
