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
        var publishing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var publishMayFinish = new ManualResetEventSlim();
        bus.Connect().Subscribe("news", _ =>
        {
            // The server is inside the SEND's publish: hold it there until the later connection has joined.
            publishing.TrySetResult();
            publishMayFinish.Wait(TestContext.CancellationToken);
        });
        var publisher = await StompTestSession.StartAsync(bus);
        publisher.Send("SEND\ndestination:/topic/news\n\nhello\0");
        await publisher.WaitUntilServerHasReadInputAsync();
        await publishing.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        using var oneShotReader = bus.PublishingConnections.Join();

        var waiting = oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken).AsTask();
        var endedWhilePublishing = waiting.IsCompleted;
        publishMayFinish.Set();
        var caughtUp = await waiting.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsFalse(endedWhilePublishing);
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
}
