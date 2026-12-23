using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Kafka.UnitTests.KafkaGroupHarness;
using static Surl.Extended.Protocol.Kafka.UnitTests.KafkaTestExchanges;

namespace Surl.Extended.Protocol.Kafka.UnitTests;

/// <summary>
/// What CreateTopics, OffsetCommit and a Metadata request that creates a topic change on the bus is
/// in the bus files, so a restart holds it (BL-2956; ADR-0100 decision 3.7).
/// </summary>
[TestClass]
public sealed class KafkaBusFilesTests
{
    private const string StorageFailedNote = "The message bus could not save its files (";

    private readonly ManualTimeProvider clock = new();

    public TestContext TestContext { get; set; } = null!;

    // CreateTopics v2: one topic "orders", one partition, replication factor 1, no assignments or configs.
    private static byte[] CreateOrders => Request(KafkaApiKey.CreateTopics, 2, CreateTopics("orders"));

    // Metadata v1 naming "orders", which v0 to v3 create when it has no log.
    private static byte[] NameOrders => Request(KafkaApiKey.Metadata, 1, [.. Int32(1), .. String("orders")]);

    // A simple commit of offset 42 on "orders" partition 0 by group "g", which has no members.
    private static byte[] CommitOrders => OffsetCommit(2, "g", -1, "", null, ("orders", [new Commit(0, 42, -1, "meta")]));

    [TestMethod]
    public async Task ServeAsync_CreateTopics_ARestartHoldsTheTopic()
    {
        var fileSystem = new InMemoryContentFileSystem(clock);

        await ServeAsync(await LoadedBusAsync(fileSystem), CreateOrders);

        var second = await LoadedBusAsync(fileSystem);
        CollectionAssert.AreEqual(new[] { "orders" }, second.GetLogTopics().ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_OffsetCommit_ARestartHoldsTheOffset()
    {
        var fileSystem = new InMemoryContentFileSystem(clock);
        var first = await LoadedBusAsync(fileSystem);
        first.CreateLog("orders");

        await ServeAsync(first, CommitOrders);

        var second = await LoadedBusAsync(fileSystem);
        Assert.AreEqual(42, second.GetCommittedOffset("g", "orders")?.Offset);
    }

    [TestMethod]
    public async Task ServeAsync_MetadataCreatesATopic_ARestartHoldsIt()
    {
        var fileSystem = new InMemoryContentFileSystem(clock);

        await ServeAsync(await LoadedBusAsync(fileSystem), NameOrders);

        var second = await LoadedBusAsync(fileSystem);
        CollectionAssert.AreEqual(new[] { "orders" }, second.GetLogTopics().ToArray());
    }

    [TestMethod]
    [DataRow(KafkaApiKey.CreateTopics)]
    [DataRow(KafkaApiKey.OffsetCommit)]
    [DataRow(KafkaApiKey.Metadata)]
    public async Task ServeAsync_ShutdownCancelsTheExchangeAsTheRequestArrives_ARestartHoldsTheChange(KafkaApiKey apiKey)
    {
        var fileSystem = new InMemoryContentFileSystem(clock);
        var first = await LoadedBusAsync(fileSystem);
        if (apiKey == KafkaApiKey.OffsetCommit)
        {
            first.CreateLog("orders");
        }

        var request = apiKey == KafkaApiKey.CreateTopics ? CreateOrders : apiKey == KafkaApiKey.OffsetCommit ? CommitOrders : NameOrders;
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new ShutdownAfterLastByteConnection([request], shutdown);

        try
        {
            await Broker(first).ServeAsync(connection, Context(shutdown.Token));
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        var second = await LoadedBusAsync(fileSystem);
        CollectionAssert.AreEqual(new[] { "orders" }, second.GetLogTopics().ToArray());
        Assert.AreEqual(apiKey == KafkaApiKey.OffsetCommit ? 42 : null, second.GetCommittedOffset("g", "orders")?.Offset);
    }

    [TestMethod]
    public async Task ServeAsync_CreateTopicsDroppedAtALaterTopic_ARestartHoldsTheTopicsAlreadyCreated()
    {
        var fileSystem = new InMemoryContentFileSystem(clock);
        var faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Command = "CreateTopics", Path = "payments" });
        var connection = new InMemoryConnection([Request(KafkaApiKey.CreateTopics, 2, CreateTopics("orders", "payments"))]);
        var context = Context(TestContext.CancellationToken) with { Faults = faults, Events = new RecordingSurlEventPublisher() };

        await Broker(await LoadedBusAsync(fileSystem)).ServeAsync(connection, context);

        Assert.IsTrue(connection.Aborted);
        var second = await LoadedBusAsync(fileSystem);
        CollectionAssert.AreEqual(new[] { "orders" }, second.GetLogTopics().ToArray());
    }

    [TestMethod]
    [DataRow(KafkaApiKey.CreateTopics)]
    [DataRow(KafkaApiKey.OffsetCommit)]
    [DataRow(KafkaApiKey.Metadata)]
    public async Task ServeAsync_WhenTheBusFilesCannotBeWritten_IsNotedAndAnswered(KafkaApiKey apiKey)
    {
        var bus = await LoadedBusAsync(new InMemoryContentFileSystem(clock, maxTotalBytes: 1));
        bus.CreateLog("orders");
        var request = apiKey == KafkaApiKey.CreateTopics ? CreateOrders : apiKey == KafkaApiKey.OffsetCommit ? CommitOrders : NameOrders;

        var (written, log) = await ServeAsync(bus, request);

        Assert.IsNotEmpty(written);
        Assert.IsTrue(log.Notes.Any(note => note.StartsWith(StorageFailedNote, StringComparison.Ordinal)));
    }

    // [topics], each with one partition and replication factor 1; timeout_ms 30000, validate_only false.
    private static byte[] CreateTopics(params string[] names) =>
    [
        .. Int32(names.Length),
        .. names.SelectMany(name => (byte[])[.. String(name), .. Int32(1), .. Int16(1), .. Int32(0), .. Int32(0)]),
        .. Int32(30000),
        0,
    ];

    private KafkaBroker Broker(Surl.MessageBus.MessageBus bus) => new(
        new UnitTestKafkaAuthenticationPolicy(true, "PLAIN"),
        [
            new KafkaCreateTopicsAnswerer(bus),
            new KafkaOffsetCommitAnswerer(new KafkaGroupCoordinator(clock), bus),
            new KafkaMetadataAnswerer(bus),
        ]);

    private async Task<(byte[] Written, RecordingExchangeLog Log)> ServeAsync(Surl.MessageBus.MessageBus bus, byte[] request)
    {
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection([request]);

        await Broker(bus).ServeAsync(connection, Context(TestContext.CancellationToken, log));

        return (connection.WrittenBytes, log);
    }

    private async Task<Surl.MessageBus.MessageBus> LoadedBusAsync(InMemoryContentFileSystem fileSystem)
    {
        var bus = new Surl.MessageBus.MessageBus(clock);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, Path.Join(InMemoryContentFileSystem.RootPath, ".surl")), TestContext.CancellationToken);
        return bus;
    }
}
