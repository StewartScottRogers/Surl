using Surl.Content;
using Surl.Core;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The message bus store's operations (ADR-0200 decision 5, BL-2481): each one run through
/// <see cref="ComposedStores.RunOperationAsync"/> gives the result, events and refusals of its typed member.
/// </summary>
[TestClass]
public sealed class MessageBusStoreOperationsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_TheBus_ListsItsFiveOperationsWithKinds()
    {
        await using var serving = Create();

        var bus = serving.Stores.DescribeStores().Single(description => description.Store == StoreName.Bus);

        CollectionAssert.AreEqual(new[] { "publish", "enqueue", "browse_queue", "read_retained", "read_log" }, bus.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.Read, StoreOperationKind.List },
            bus.Operations.Select(operation => operation.Kind).ToArray());
    }

    [TestMethod]
    public async Task Publish_ThroughTheGenericCall_GivesTheTypedMembersResultAndEvents()
    {
        await using var typed = Create();
        await using var generic = Create();
        await using var typedEvents = typed.Events.Subscribe(new SurlEventSubscriptionOptions());
        await using var genericEvents = generic.Events.Subscribe(new SurlEventSubscriptionOptions());

        var expected = await typed.Stores.SeedPublishAsync(new BusMessage("log/t", "hi"u8.ToArray()) { Retain = true }, TestContext.CancellationToken);
        var writer = new RecordingWriter();
        await generic.Stores.RunOperationAsync(
            StoreName.Bus,
            "publish",
            Arguments(("topic", StoreArgumentValue.Text("log/t")), ("payload", StoreArgumentValue.Bytes("hi"u8.ToArray())), ("retain", StoreArgumentValue.Flag(true))),
            writer,
            TestContext.CancellationToken);

        Assert.AreEqual(MessageBusOutcome.Succeeded, expected.Outcome);
        CollectionAssert.AreEqual(
            new[] { $"delivered_subscription_count={expected.DeliveredSubscriptionCount}", $"queued_count={expected.QueuedCount}", $"full_queue_count={expected.FullQueueCount}", $"log_offset={expected.LogOffset}" },
            writer.Lines.ToArray());
        CollectionAssert.AreEqual(Changes(typedEvents), Changes(genericEvents));
        Assert.IsTrue(generic.Stores.ReadRetainedMessage("log/t").IsFound);
    }

    [TestMethod]
    public async Task Publish_ARefusedTopic_IsRefusedLikeTheTypedMembersOutcome()
    {
        await using var serving = Create();
        var outcome = (await serving.Stores.SeedPublishAsync(new BusMessage("bad topic#", "x"u8.ToArray()), TestContext.CancellationToken)).Outcome;

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(
            serving, "publish", Arguments(("topic", StoreArgumentValue.Text("bad topic#")), ("payload", StoreArgumentValue.Bytes("x"u8.ToArray())))));

        Assert.AreNotEqual(MessageBusOutcome.Succeeded, outcome);
        Assert.AreEqual($"the message bus refused the message: {outcome}", refusal.Message);
    }

    [TestMethod]
    public async Task Enqueue_ADeclaredQueue_PutsTheMessageThereAsTheTypedMemberDoes()
    {
        await using var typed = Create();
        await using var generic = Create();
        DeclareOrders(typed);
        DeclareOrders(generic);
        await using var typedEvents = typed.Events.Subscribe(new SurlEventSubscriptionOptions());
        await using var genericEvents = generic.Events.Subscribe(new SurlEventSubscriptionOptions());

        var outcome = await typed.Stores.SeedEnqueueAsync("orders", new BusMessage("t", "one"u8.ToArray()), TestContext.CancellationToken);
        var writer = await RunAsync(
            generic, "enqueue", Arguments(("queue_name", StoreArgumentValue.Text("orders")), ("topic", StoreArgumentValue.Text("t")), ("payload", StoreArgumentValue.Bytes("one"u8.ToArray()))));
        _ = await RunAsync(generic, "enqueue", Arguments(("queue_name", StoreArgumentValue.Text("orders")), ("payload", StoreArgumentValue.Bytes("two"u8.ToArray()))));

        Assert.AreEqual(MessageBusOutcome.Succeeded, outcome);
        CollectionAssert.AreEqual(new[] { "queue_name=orders" }, writer.Lines.ToArray());
        Assert.AreEqual("t", generic.Stores.BrowseQueue("orders").Value!.Messages[0].Message.Topic);
        Assert.AreEqual("orders", generic.Stores.BrowseQueue("orders").Value!.Messages[1].Message.Topic);
        Assert.AreEqual(Changes(typedEvents).First(), Changes(genericEvents).First());
    }

    [TestMethod]
    public async Task Enqueue_AnUndeclaredQueue_IsRefusedAsTheTypedMemberReportsUnknownQueue()
    {
        await using var serving = Create();
        var outcome = await serving.Stores.SeedEnqueueAsync("ghost", new BusMessage("ghost", "x"u8.ToArray()), TestContext.CancellationToken);

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(
            serving, "enqueue", Arguments(("queue_name", StoreArgumentValue.Text("ghost")), ("payload", StoreArgumentValue.Bytes("x"u8.ToArray())))));

        Assert.AreEqual(MessageBusOutcome.UnknownQueue, outcome);
        Assert.AreEqual("the message bus refused the message: UnknownQueue", refusal.Message);
    }

    [TestMethod]
    public async Task BrowseQueue_ThroughTheGenericCall_WritesThePageTheTypedMemberReturns()
    {
        await using var serving = Create();
        DeclareOrders(serving);
        _ = await serving.Stores.SeedEnqueueAsync("orders", new BusMessage("t", "one"u8.ToArray()), TestContext.CancellationToken);
        _ = await serving.Stores.SeedEnqueueAsync("orders", new BusMessage("t", "two"u8.ToArray()), TestContext.CancellationToken);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        var all = await RunAsync(serving, "browse_queue", Arguments(("queue_name", StoreArgumentValue.Text("orders"))));
        var paged = await RunAsync(
            serving, "browse_queue", Arguments(("queue_name", StoreArgumentValue.Text("orders")), ("after_position", StoreArgumentValue.Integer(-1)), ("limit", StoreArgumentValue.Integer(1))));

        Assert.AreEqual(2, serving.Stores.BrowseQueue("orders").Value!.Messages.Count);
        CollectionAssert.AreEqual(
            new[] { "ready_count=2", "in_flight_count=0", "has_more=False", "[messages", "{", "position=0", "topic=t", "payload=3", "}", "{", "position=1", "topic=t", "payload=3", "}", "]" },
            all.Lines.ToArray());
        CollectionAssert.Contains(paged.Lines.ToArray(), "has_more=True");
        Assert.IsFalse(subscription.TryRead(out _));
    }

    [TestMethod]
    public async Task BrowseQueue_UnknownQueueOrBadArguments_AreRefusedWithTheTypedMembersReason()
    {
        await using var serving = Create();
        var notFound = serving.Stores.BrowseQueue("nope");
        var badLimit = serving.Stores.BrowseQueue("nope", -1, 0);

        var missing = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "browse_queue", Arguments(("queue_name", StoreArgumentValue.Text("nope")))));
        var zeroLimit = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "browse_queue", Arguments(("queue_name", StoreArgumentValue.Text("nope")), ("limit", StoreArgumentValue.Integer(0)))));
        var hugeLimit = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "browse_queue", Arguments(("queue_name", StoreArgumentValue.Text("nope")), ("limit", StoreArgumentValue.Integer(long.MaxValue)))));
        var lowPosition = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "browse_queue", Arguments(("queue_name", StoreArgumentValue.Text("nope")), ("after_position", StoreArgumentValue.Integer(long.MinValue)))));

        Assert.AreEqual(notFound.Reason, missing.Message);
        Assert.AreEqual(badLimit.Reason, zeroLimit.Message);
        Assert.AreEqual(badLimit.Reason, hugeLimit.Message);
        Assert.AreEqual(badLimit.Reason, lowPosition.Message);
    }

    [TestMethod]
    public async Task ReadRetained_ThroughTheGenericCall_WritesTheRetainedMessageOrRefusesWhenThereIsNone()
    {
        await using var serving = Create();
        _ = await serving.Stores.SeedPublishAsync(new BusMessage("a/b", "kept"u8.ToArray()) { Retain = true, ContentType = "text/plain" }, TestContext.CancellationToken);
        var absent = serving.Stores.ReadRetainedMessage("a/c");

        var writer = await RunAsync(serving, "read_retained", Arguments(("topic", StoreArgumentValue.Text("a/b"))));
        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "read_retained", Arguments(("topic", StoreArgumentValue.Text("a/c")))));

        CollectionAssert.AreEqual(new[] { "topic=a/b", "payload=4", "content_type=text/plain" }, writer.Lines.ToArray());
        Assert.AreEqual(absent.Reason, refusal.Message);
        Assert.IsTrue(serving.Stores.ReadRetainedMessage("a/b").IsFound);
    }

    [TestMethod]
    public async Task ReadLog_ThroughTheGenericCall_WritesThePageTheTypedMemberReturnsAndRefusesLikeIt()
    {
        await using var serving = Create();
        foreach (var text in new[] { "x", "y", "z" })
        {
            _ = await serving.Stores.SeedPublishAsync(new BusMessage("log/t", System.Text.Encoding.ASCII.GetBytes(text)), TestContext.CancellationToken);
        }

        var all = await RunAsync(serving, "read_log", Arguments(("topic", StoreArgumentValue.Text("log/t"))));
        var paged = await RunAsync(
            serving, "read_log", Arguments(("topic", StoreArgumentValue.Text("log/t")), ("from_offset", StoreArgumentValue.Integer(1)), ("limit", StoreArgumentValue.Integer(1))));
        var noLog = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "read_log", Arguments(("topic", StoreArgumentValue.Text("nope/t")))));
        var outside = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "read_log", Arguments(("topic", StoreArgumentValue.Text("log/t")), ("from_offset", StoreArgumentValue.Integer(99)))));

        CollectionAssert.AreEqual(
            new[] { "next_offset=3", "high_watermark=3", "has_more=False", "[records", "{", "offset=0", "payload=1", "}", "{", "offset=1", "payload=1", "}", "{", "offset=2", "payload=1", "}", "]" },
            all.Lines.ToArray());
        CollectionAssert.Contains(paged.Lines.ToArray(), "has_more=True");
        Assert.AreEqual(serving.Stores.ReadLog("nope/t").Reason, noLog.Message);
        Assert.AreEqual(serving.Stores.ReadLog("log/t", 99).Reason, outside.Message);
    }

    [TestMethod]
    public async Task TheRegistration_IsTheBusStore_WithNoFolderAndNoSave()
    {
        await using var serving = Create();

        var store = serving.Stores.RegisteredStores.Single(candidate => candidate.Name == StoreName.Bus);

        Assert.IsInstanceOfType<MessageBusStoreRegistration>(store);
        Assert.IsNull(store.FolderName);
        CollectionAssert.AreEqual(BuiltInStoreOrder.Before(store.Name).ToArray(), store.Dependencies.ToArray());
        Assert.IsEmpty(store.LoadsAfter);
        Assert.IsEmpty(store.Agreements);
        await store.SaveAsync(null!, TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task ResetAndRestore_RunThroughTheRegistration_AndReturnTheBusToWhatWasTaken()
    {
        await using var serving = Create();
        _ = await serving.Stores.SeedPublishAsync(new BusMessage("a/b", "kept"u8.ToArray()) { Retain = true }, TestContext.CancellationToken);
        var snapshot = await serving.Stores.TakeSnapshotAsync(StoreName.Bus, TestContext.CancellationToken);

        await serving.Stores.ResetAsync(StoreName.Bus, TestContext.CancellationToken);
        Assert.IsFalse(serving.Stores.ReadRetainedMessage("a/b").IsFound);
        await serving.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        Assert.IsTrue(serving.Stores.ReadRetainedMessage("a/b").IsFound);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "publish")]
    [DataRow(true, DisplayName = "enqueue")]
    public async Task Seed_WithACancelledToken_ARestartOverTheFilesHoldsTheMessage(bool enqueue)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var first = await LoadedBusAsync(fileSystem);
        using (var connection = first.Connect())
        {
            _ = connection.DeclareQueue("orders", new BusQueueFlags(Durable: true));
        }

        var registration = new MessageBusStoreRegistration(first, TimeProvider.System);
        var cancelled = new CancellationToken(canceled: true);
        var message = new BusMessage("orders", "one"u8.ToArray()) { Retain = !enqueue };
        if (enqueue)
        {
            Assert.AreEqual(MessageBusOutcome.Succeeded, await registration.SeedEnqueueAsync("orders", message, cancelled));
        }
        else
        {
            Assert.AreEqual(MessageBusOutcome.Succeeded, (await registration.SeedPublishAsync(message, cancelled)).Outcome);
        }

        var second = await LoadedBusAsync(fileSystem);
        using var reading = second.Connect();
        var found = enqueue ? reading.GetFromQueue("orders").Delivery?.Message : second.GetRetainedMessage("orders");
        Assert.AreEqual("one", System.Text.Encoding.ASCII.GetString(found!.Payload.Span));
    }

    private async Task<MessageBus.MessageBus> LoadedBusAsync(InMemoryContentFileSystem fileSystem)
    {
        var bus = new MessageBus.MessageBus(TimeProvider.System);
        await bus.LoadAsync(new MessageBusFiles(fileSystem, Path.Join(InMemoryContentFileSystem.RootPath, ".surl")), TestContext.CancellationToken);
        return bus;
    }
    private static IReadOnlyDictionary<string, StoreArgumentValue> Arguments(params (string Name, StoreArgumentValue Value)[] values) =>
        values.ToDictionary(pair => pair.Name, pair => pair.Value);

    private static void DeclareOrders(TestStoreInstance serving)
    {
        using var connection = serving.Stores.Bus.Connect();
        _ = connection.DeclareQueue("orders", new BusQueueFlags(Durable: true));
    }

    private static StoreChangeName[] Changes(SurlEventSubscription subscription)
    {
        var changes = new List<StoreChangeName>();
        while (subscription.TryRead(out var published))
        {
            if (published is StoreChangedEvent changed)
            {
                changes.Add(changed.Change);
            }
        }

        return [.. changes];
    }

    private async Task<RecordingWriter> RunAsync(TestStoreInstance serving, string operation, IReadOnlyDictionary<string, StoreArgumentValue> arguments)
    {
        var writer = new RecordingWriter();
        await serving.Stores.RunOperationAsync(StoreName.Bus, operation, arguments, writer, TestContext.CancellationToken);
        return writer;
    }

    private static TestStoreInstance Create() =>
        TestStoreInstance.Create(allowAnonymous: true, maxUploadBytes: ExchangeLimits.Default.MaxUploadBytes);

    private sealed class RecordingWriter : IStoreResultWriter
    {
        public List<string> Lines { get; } = [];

        public void Text(string name, string? value) => Lines.Add($"{name}={value}");

        public void Number(string name, long value) => Lines.Add($"{name}={value}");

        public void Flag(string name, bool value) => Lines.Add($"{name}={value}");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Lines.Add($"{name}={value.Length}");

        public void BeginList(string name) => Lines.Add($"[{name}");

        public void BeginItem() => Lines.Add("{");

        public void EndItem() => Lines.Add("}");

        public void EndList() => Lines.Add("]");
    }
}
