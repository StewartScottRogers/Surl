using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.MessageBus;

/// <summary>
/// Changes and out-of-space faults made outside a connection name the exchange they are given
/// (ADR-0124 decisions 1 and 4, BL-2995), and a connection that outlives an exchange names the one
/// it is serving now.
/// </summary>
[TestClass]
public sealed class MessageBusExchangeNamingTests
{
    private static readonly BusExchange Exchange = new(7, "mqtt://127.0.0.1:1883/", "mqtt");

    private readonly SettableTimeProvider clock = new();
    private readonly RecordingSurlEventPublisher events = new();

    [TestMethod]
    public void PublishPublishToQueueAndCreateLog_GivenAnExchange_PutItsIdOnEveryStoreChange()
    {
        var bus = new MessageBus(clock, events: events);
        using var connection = bus.Connect();
        connection.DeclareQueue("q");
        connection.BindQueue("q", "a/b");
        connection.Subscribe("a/b", _ => { });
        var mark = events.Events.Count;

        bus.Publish(Message("a/b"), "alice", Exchange);
        bus.PublishToQueue("q", Message("t"), "alice", Exchange);
        bus.PublishToQueue("q", Message("t"), "alice", onlyWhenConsumed: false, Exchange);
        bus.CreateLog("c/d", Exchange);

        var changes = events.Events.Skip(mark).OfType<StoreChangedEvent>().ToList();
        Assert.HasCount(6, changes);
        Assert.IsTrue(changes.All(change => change.ExchangeId == 7));
    }

    [TestMethod]
    public void PublishPublishToQueueAndCreateLog_WithoutAnExchange_StillPublishNullEvenAfterAFormWithOne()
    {
        var bus = new MessageBus(clock, events: events);
        using var connection = bus.Connect();
        connection.DeclareQueue("q");
        bus.Publish(Message("a/b"), "alice", Exchange);
        var mark = events.Events.Count;

        bus.Publish(Message("a/b"));
        bus.PublishToQueue("q", Message("t"));
        bus.CreateLog("c/d");
        bus.Publish(Message("a/b"), "alice", exchange: null);

        var changes = events.Events.Skip(mark).OfType<StoreChangedEvent>().ToList();
        Assert.HasCount(4, changes);
        Assert.IsTrue(changes.All(change => change.ExchangeId is null));
    }

    [TestMethod]
    public void PublishAndPublishToQueue_GivenAnExchangeAndOutOfSpace_PutItsIdListenUrlAndSchemeOnTheFaultPointAndEvent()
    {
        var plan = new SpendingFaultPlan(new FaultRule("f1", FaultKind.OutOfSpace));
        var bus = new MessageBus(clock, events: events, faults: plan);
        using var connection = bus.Connect();
        connection.DeclareQueue("q");

        var refused = bus.Publish(Message("a/b"), "alice", Exchange);
        var queueRefused = bus.PublishToQueue("q", Message("t"), "alice", Exchange);
        var immediateRefused = bus.PublishToQueue("q", Message("t"), "alice", onlyWhenConsumed: true, Exchange);

        Assert.AreEqual(MessageBusOutcome.StoreFull, refused.Outcome);
        Assert.AreEqual(MessageBusOutcome.QueueFull, queueRefused);
        Assert.AreEqual(MessageBusOutcome.QueueFull, immediateRefused);
        CollectionAssert.AreEqual(
            new[] { Point("a/b"), Point("$queue/q"), Point("$queue/q") },
            plan.Points.ToArray());
        CollectionAssert.AreEqual(
            new[] { Applied("a/b"), Applied("$queue/q"), Applied("$queue/q") },
            events.Events.OfType<FaultAppliedEvent>().ToArray());
    }

    [TestMethod]
    public void Exchange_SetOnAKeptConnection_NamesTheExchangeItIsServingNow()
    {
        var bus = new MessageBus(clock, events: events);
        using var connection = bus.Connect("alice", Exchange);

        connection.Exchange = Exchange with { ExchangeId = 8 };
        connection.Publish(Message("a/b"));
        connection.Exchange = null;
        connection.Publish(Message("a/b"));

        CollectionAssert.AreEqual(
            new long?[] { 8, null },
            events.Events.OfType<StoreChangedEvent>().Select(change => change.ExchangeId).ToArray());
    }

    [TestMethod]
    public void CommitOffset_GivenAnExchange_PutsItsIdOnTheChangeAndWithoutOnePutsNull()
    {
        var bus = new MessageBus(clock, events: events);

        bus.CommitOffset("alice", "g", "a/b", 1, -1, metadata: null, Exchange);
        bus.CommitOffset("alice", "g", "a/b", 2, -1, metadata: null);

        CollectionAssert.AreEqual(
            new long?[] { 7, null },
            events.Events.OfType<StoreChangedEvent>().Select(change => change.ExchangeId).ToArray());
    }

    [TestMethod]
    public void Of_AnExchangeContext_TakesItsIdTheListenUrlAsReportedAndItsScheme()
    {
        var context = new ExchangeContext(
            7,
            new ListenUrl("mqtt", "127.0.0.1", 0).WithBoundPort(1883),
            new IPEndPoint(IPAddress.Loopback, 1883),
            new IPEndPoint(IPAddress.Loopback, 50000),
            Log: null!,
            clock,
            CancellationToken.None);

        Assert.AreEqual(Exchange, BusExchange.Of(context));
        Assert.ThrowsExactly<ArgumentNullException>(() => BusExchange.Of(null!));
    }

    private static FaultPoint Point(string path) =>
        new(FaultStage.StoreWrite) { ExchangeId = 7, ListenUrl = "mqtt://127.0.0.1:1883/", Scheme = "mqtt", Account = "alice", Path = path };

    private static FaultAppliedEvent Applied(string path) => new("f1", FaultKind.OutOfSpace, FaultStage.StoreWrite, 7, path);

    private static BusMessage Message(string topic) => new(topic, Encoding.UTF8.GetBytes("x"));
}
