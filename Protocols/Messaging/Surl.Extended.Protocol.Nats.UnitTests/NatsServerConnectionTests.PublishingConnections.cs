using Surl.MessageBus;

namespace Surl.Extended.Protocol.Nats.UnitTests;

/// <summary>
/// A NATS connection joins <c>MessageBus.PublishingConnections</c> (BL-2306; ADR-0100 decision 3.11), so
/// a later connection's one-shot read - MQTT's <c>SUBSCRIBE</c> waits with
/// <c>WaitForEarlierConnectionsAsync</c> - sees what a <c>PUB</c> without <c>verbose</c> mode put on the bus.
/// </summary>
public sealed partial class NatsServerConnectionTests
{
    [TestMethod]
    public async Task ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered()
    {
        var bus = new Surl.MessageBus.MessageBus(
            TimeProvider.System,
            configuration: new MessageBusConfiguration { Topics = [new DeclaredTopic("news", retain: true)] });
        var login = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var policy = new UnitTestNatsAuthenticationPolicy { LoginsHeldUntil = login.Task };
        var server = new NatsServer(policy, bus);

        // One chunk, its login held: the later connection joins while the publisher is still handling it.
        var publisher = Open(server, Connect() + "PUB news 5\r\nhello\r\n");
        await policy.LoginAsked.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        using var oneShotReader = bus.PublishingConnections.Join();
        var waiting = oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken).AsTask();
        Assert.IsFalse(waiting.IsCompleted);

        login.SetResult();
        var caughtUp = await waiting.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
        var read = bus.Connect().Subscribe("news", _ => { }, includeRetained: true);
        Assert.HasCount(1, read.RetainedMessages);
        Assert.AreEqual("hello", System.Text.Encoding.UTF8.GetString(read.RetainedMessages[0].Payload.Span));
        await CloseAsync(publisher);
    }

    [TestMethod]
    public async Task ServeAsync_ClosedConnection_LeavesSoALaterConnectionsWaitEnds()
    {
        var bus = UnitTestMessageBus.Create();
        var server = new NatsServer(new UnitTestNatsAuthenticationPolicy(), bus);
        var publisher = Open(server, Connect());
        publisher.Connection.Send("PUB news 1\r\na\r\n");
        await CloseAsync(publisher);
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
    }
}
