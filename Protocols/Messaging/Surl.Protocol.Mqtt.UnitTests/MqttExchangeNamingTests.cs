using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Mqtt;

/// <summary>
/// Every change an MQTT 3.1.1 request makes to the message bus names the exchange that made it
/// (ADR-0124 decision 1, BL-2996).
/// </summary>
[TestClass]
public sealed class MqttExchangeNamingTests
{
    private readonly ManualTimeProvider clock = new();
    private readonly RecordingSurlEventPublisher events = new();
    private int seededEventCount;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ARetainedPublish_RecordsItsBusChangesWithTheExchangeId()
    {
        var bus = new MessageBus.MessageBus(clock, events: events);

        await ServeAsync(bus, holdSubscriptionCount: null, ClientPackets.Publish(0x31, "a/b", "hi"));

        AssertChangesNameTheExchange(StoreChange.Written, StoreChange.Published);
    }

    [TestMethod]
    [DataRow(null, DisplayName = "A one-shot subscribe")]
    [DataRow(1, DisplayName = "A held subscription")]
    public async Task ServeAsync_ASubscribeReachingAnExpiredRetainedMessage_RecordsItsRemovalWithTheExchangeId(int? holdSubscriptionCount)
    {
        var bus = new MessageBus.MessageBus(clock, events: events);
        bus.Publish(new BusMessage("a/b", "hi"u8.ToArray()) { Retain = true, ExpiresAt = clock.GetUtcNow().AddSeconds(1) });
        clock.Advance(TimeSpan.FromSeconds(2));
        seededEventCount = events.Events.Count;

        await ServeAsync(bus, holdSubscriptionCount, ClientPackets.Subscribe(1, ("a/b", 0)));

        AssertChangesNameTheExchange(StoreChange.Deleted);
    }

    [TestMethod]
    public async Task ServeAsync_APublishUnderAnOutOfSpaceRuleScopedToItsScheme_IsAFaultOfThatExchange()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.OutOfSpace) { Scheme = "mqtt" });
        var bus = new MessageBus.MessageBus(clock, events: events, faults: plan);

        await ServeAsync(bus, holdSubscriptionCount: null, ClientPackets.Publish(0x31, "a/b", "hi"));

        var point = plan.Points.Single();
        Assert.AreEqual(7L, point.ExchangeId);
        Assert.AreEqual("mqtt://127.0.0.1:18883/", point.ListenUrl);
        Assert.AreEqual("mqtt", point.Scheme);
    }

    private void AssertChangesNameTheExchange(params StoreChangeName[] expected)
    {
        var changes = events.Events.Skip(seededEventCount).OfType<StoreChangedEvent>().ToList();
        CollectionAssert.AreEqual(expected, changes.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(expected.Select(_ => (long?)7).ToArray(), changes.Select(change => change.ExchangeId).ToArray());
    }

    private async Task ServeAsync(MessageBus.MessageBus bus, int? holdSubscriptionCount, byte[] packet)
    {
        var server = new MqttProtocolServer(bus, new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.AcceptedUnchecked), holdSubscriptionCount);
        var connection = new InMemoryConnection(RecordedFixture.Whole(ClientPackets.Join(ClientPackets.CurlConnect(), packet)));
        var context = MqttTestExchange.Context(clock, TestContext.CancellationToken) with { ExchangeId = 7 };

        await server.ServeAsync(connection, context);
        await connection.DisposeAsync();
    }
}
