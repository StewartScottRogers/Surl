using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Redis.RedisTestExchanges;

namespace Surl.Extended.Protocol.Redis;

/// <summary>A <c>PUBLISH</c>'s bus changes name its exchange (ADR-0124 decision 1, BL-3000).</summary>
[TestClass]
public sealed class RedisPublishExchangeNamingTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Publish_OnAChannelThatIsABusTopic_PutsItsExchangeIdOnEveryBusChange()
    {
        var events = new RecordingSurlEventPublisher();
        var bus = new MessageBus.MessageBus(TimeProvider.System, events: events);
        using var other = bus.Connect();
        other.DeclareQueue("q");
        other.BindQueue("q", "news");
        other.Subscribe("news", _ => { });
        var mark = events.Events.Count;
        var server = new RedisServer(new UnitTestRedisAuthenticationPolicy(true), new RedisKeyspace(), new RedisPubSub(bus));
        var connection = Connection([Command("PUBLISH", "news", "hi")]);

        await server.ServeAsync(connection, Context(TestContext.CancellationToken) with { ExchangeId = 41 });

        var changes = events.Events.Skip(mark).OfType<StoreChangedEvent>().ToArray();
        CollectionAssert.AreEquivalent(
            new StoreChangeName[] { StoreChange.Published, StoreChange.Enqueued, StoreChange.Delivered },
            changes.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(new long?[] { 41, 41, 41 }, changes.Select(change => change.ExchangeId).ToArray());
    }
}
