using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Kafka.UnitTests.KafkaRecordBatches;
using static Surl.Extended.Protocol.Kafka.UnitTests.KafkaTestExchanges;

namespace Surl.Extended.Protocol.Kafka.UnitTests;

/// <summary>
/// Every bus change the Kafka broker makes names the exchange whose request made it (ADR-0124
/// decision 1, BL-2998): a produce, a topic created because it was asked for or named, and a
/// committed offset.
/// </summary>
[TestClass]
public sealed class KafkaExchangeNamingTests
{
    private const long ExchangeId = 41;

    private static readonly byte[] NullString = [0xFF, 0xFF];

    private readonly ManualTimeProvider clock = new();
    private readonly RecordingSurlEventPublisher events = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_AProduceToANewTopicWithASubscriberAndAQueue_PutsItsExchangeIdOnEveryBusChange()
    {
        var bus = Bus();
        using var other = bus.Connect();
        other.DeclareQueue("q");
        other.BindQueue("q", "orders");
        other.Subscribe("orders", _ => { });
        var mark = events.Events.Count;

        await ServeAsync(bus, new KafkaProduceAnswerer(bus), Produce("orders", Batch([Record(0, "a")])));

        var changes = BusChangesSince(mark);
        CollectionAssert.AreEquivalent(
            new StoreChangeName[] { StoreChange.Written, StoreChange.Published, StoreChange.Enqueued, StoreChange.Delivered },
            changes.Select(change => change.Change).ToArray());
        AssertAllNameTheExchange(changes);
    }

    [TestMethod]
    public async Task ServeAsync_ACreateTopics_PutsItsExchangeIdOnTheBusChange()
    {
        var bus = Bus();
        byte[] fields = [.. Int32(1), .. String("orders"), .. Int32(1), .. Int16(1), .. Int32(0), .. Int32(0), .. Int32(30000), 0];

        await ServeAsync(bus, new KafkaCreateTopicsAnswerer(bus), Request(KafkaApiKey.CreateTopics, 4, fields));

        var changes = BusChangesSince(0);
        CollectionAssert.AreEqual(new StoreChangeName[] { StoreChange.Written }, changes.Select(change => change.Change).ToArray());
        AssertAllNameTheExchange(changes);
    }

    [TestMethod]
    public async Task ServeAsync_AMetadataThatCreatesATopicByNamingIt_PutsItsExchangeIdOnTheBusChange()
    {
        var bus = Bus();

        await ServeAsync(bus, new KafkaMetadataAnswerer(bus), Request(KafkaApiKey.Metadata, 4, [.. Int32(1), .. String("orders"), 1]));

        var changes = BusChangesSince(0);
        CollectionAssert.AreEqual(new StoreChangeName[] { StoreChange.Written }, changes.Select(change => change.Change).ToArray());
        AssertAllNameTheExchange(changes);
    }

    [TestMethod]
    public async Task ServeAsync_AnOffsetCommit_PutsItsExchangeIdOnTheBusChange()
    {
        var bus = Bus();
        bus.CreateLog("t");
        var mark = events.Events.Count;

        await ServeAsync(
            bus,
            new KafkaOffsetCommitAnswerer(new KafkaGroupCoordinator(clock), bus),
            KafkaGroupHarness.SimpleCommit("g", "t", 42));

        var changes = BusChangesSince(mark);
        CollectionAssert.AreEqual(new StoreChangeName[] { StoreChange.Committed }, changes.Select(change => change.Change).ToArray());
        AssertAllNameTheExchange(changes);
    }

    private Surl.MessageBus.MessageBus Bus() => new(clock, events: events);

    private async Task ServeAsync(Surl.MessageBus.MessageBus bus, IKafkaApiAnswerer answerer, byte[] request)
    {
        var broker = new KafkaBroker(new UnitTestKafkaAuthenticationPolicy(true, "PLAIN"), [answerer]);
        var context = Context(TestContext.CancellationToken) with { ExchangeId = ExchangeId, Events = events };

        await broker.ServeAsync(new InMemoryConnection([request]), context);
    }

    private StoreChangedEvent[] BusChangesSince(int mark) =>
        [.. events.Events.Skip(mark).OfType<StoreChangedEvent>().Where(change => change.Store == StoreKind.Bus)];

    private static void AssertAllNameTheExchange(StoreChangedEvent[] changes) =>
        CollectionAssert.AreEqual(
            Enumerable.Repeat((long?)ExchangeId, changes.Length).ToArray(),
            changes.Select(change => change.ExchangeId).ToArray());

    // A Produce v3: no transactional_id, acks -1, timeout_ms 30000, one topic with partition 0.
    private static byte[] Produce(string topic, byte[] records) => Request(
        KafkaApiKey.Produce,
        3,
        [.. NullString, .. Int16(-1), .. Int32(30000), .. Int32(1), .. String(topic), .. Int32(1), .. Int32(0), .. Int32(records.Length), .. records]);
}
