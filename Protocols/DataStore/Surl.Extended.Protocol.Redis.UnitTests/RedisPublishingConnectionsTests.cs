using Surl.MessageBus;

namespace Surl.Extended.Protocol.Redis;

/// <summary>
/// A Redis connection joins <c>MessageBus.PublishingConnections</c> (BL-2310; ADR-0100 decision 3.11),
/// so a later connection's one-shot read - MQTT's <c>SUBSCRIBE</c> waits with
/// <c>WaitForEarlierConnectionsAsync</c> - sees what a <c>PUBLISH</c> put on the bus, though its client
/// did not wait for the integer reply.
/// </summary>
[TestClass]
public sealed class RedisPublishingConnectionsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_PublishWhoseReplyTheClientDoesNotWaitFor_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered()
    {
        var bus = new MessageBus.MessageBus(
            new ManualTimeProvider(),
            configuration: new MessageBusConfiguration { Topics = [new DeclaredTopic("news", retain: true)] });
        var server = new RedisTestServer(bus: bus);
        var publisher = await server.OpenAsync(TestContext.CancellationToken, "*3\r\n$7\r\nPUBLISH\r\n$4\r\nnews\r\n$1\r\nx\r\n");
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
        var read = bus.Connect().Subscribe("news", _ => { }, includeRetained: true);
        Assert.HasCount(1, read.RetainedMessages);
        await publisher.CloseAsync();
    }

    [TestMethod]
    public async Task ServeAsync_EndedConnection_LeavesSoALaterConnectionsWaitEnds()
    {
        var bus = new MessageBus.MessageBus(new ManualTimeProvider());
        var server = new RedisTestServer(bus: bus);
        await server.SendAsync(TestContext.CancellationToken, "*1\r\n$4\r\nPING\r\n");
        using var oneShotReader = bus.PublishingConnections.Join();

        var caughtUp = await oneShotReader.WaitForEarlierConnectionsAsync(new ManualTimeProvider(), TestContext.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsTrue(caughtUp);
    }
}
