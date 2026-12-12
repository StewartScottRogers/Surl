using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>sse</c> store (ADR-0220 decisions 7 and 8) over a book of streams made directly, with no server started: a test builds,
/// feeds and ends streams through the generic operations, and resets, snapshots and restores them with the instance.
/// </summary>
[TestClass]
public sealed class ServerSentEventStoreOperationsTests
{
    private static readonly StoreName Sse = new("sse");

    public TestContext TestContext { get; set; } = null!;

    private static TestStoreInstance Create(ServerSentEventStreams? streams = null) =>
        TestStoreInstance.Create(additionalStoresOverEvents: [events => ServerSentEventStoreRegistration.For(streams ?? new ServerSentEventStreams(), events)]);

    private Task<TestStoreResultWriter> RunAsync(TestStoreInstance instance, string operation, params (string Name, object Value)[] given) =>
        RunWithWriterAsync(instance, operation, new TestStoreResultWriter(), given);

    private async Task<TestStoreResultWriter> RunWithWriterAsync(TestStoreInstance instance, string operation, TestStoreResultWriter writer, (string Name, object Value)[] given)
    {
        await instance.Stores.RunOperationAsync(
            Sse,
            operation,
            given.ToDictionary(
                pair => pair.Name,
                pair => pair.Value switch
                {
                    string text => StoreArgumentValue.Text(text),
                    long number => StoreArgumentValue.Integer(number),
                    _ => StoreArgumentValue.Flag((bool)pair.Value),
                },
                StringComparer.Ordinal),
            writer,
            TestContext.CancellationToken);

        return writer;
    }

    private async Task<string> RefusalOfAsync(TestStoreInstance instance, string operation, params (string Name, object Value)[] given) =>
        (await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(instance, operation, given))).Message;

    [TestMethod]
    public async Task DescribeStores_TheSseStore_ListsTheFiveOperationsWithTheirKinds()
    {
        await using var instance = Create();

        var sse = instance.Stores.DescribeStores().Single(store => store.Store == Sse);

        CollectionAssert.AreEqual(new[] { "add_stream", "add_event", "end_stream", "list_streams", "read_connections" }, sse.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.Read },
            sse.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { "path", "text", "text_base64", "open", "retry_ms", "keepalive_ms", "pace_ms", "keep_on_reset" },
            sse.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
    }

    [TestMethod]
    public async Task AddStream_WithNoText_IsAllowedAndPublishesSeeded()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "add_stream", ("path", "/events"));

        Assert.IsTrue(streams.TryGet("/events", out var stream));
        Assert.AreEqual((0, false), (stream.ItemCount, stream.Open));
        var changed = TestStoreChanges.Drain(subscription).Single();
        Assert.AreEqual((Sse, "/events", 0L, null), (changed.Store, changed.Name, changed.ByteCount, changed.ExchangeId));
        Assert.AreEqual(StoreChange.Seeded, changed.Change);
    }

    [TestMethod]
    public async Task AddStream_WithTextAndEverySetting_HoldsThemAndPublishesTheTextsBytes()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());
        const string text = "retry: 9\n\nid: 1\ndata: a\n\n";

        await RunAsync(instance, "add_stream", ("path", "/e"), ("text", text), ("open", true), ("retry_ms", 250L), ("keepalive_ms", 100L), ("pace_ms", 5L), ("keep_on_reset", true));

        Assert.IsTrue(streams.TryGet("/e", out var stream));
        Assert.AreEqual((1, true, 250, 100, 5, true), (stream.ItemCount, stream.Open, stream.RetryMilliseconds, stream.KeepAliveMilliseconds, stream.PaceMilliseconds, stream.KeepOnReset));
        Assert.AreEqual(text.Length, TestStoreChanges.Drain(subscription).Single().ByteCount);
    }

    [TestMethod]
    public async Task AddStream_TextBase64_IsTheSameTextDecoded()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);

        await RunAsync(instance, "add_stream", ("path", "/e"), ("text_base64", Convert.ToBase64String("data: a\n\n"u8.ToArray())));

        Assert.IsTrue(streams.TryGet("/e", out var stream));
        Assert.AreEqual("a", stream.Items.Single().Data);
    }

    [TestMethod]
    public async Task AddStream_WhatTheStreamsRefuse_IsTheStoresRefusalNamingTheArgumentAndAddsNothing()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);

        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e"), ("text", "data: a\n\n"), ("text_base64", "ZGF0YQ==")), "text or text_base64");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e"), ("text_base64", "not*base64!")), "text_base64 is not valid base64");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e"), ("text", "data: a\n")), "blank line");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "nope")), "start with /");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e"), ("pace_ms", 60_001L)), "pace");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e"), ("keepalive_ms", 50L)), "keep-alive");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e"), ("retry_ms", 3_600_001L)), "retry");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e"), ("retry_ms", long.MaxValue)), "retry");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e"), ("retry_ms", long.MinValue)), "retry");
        Assert.AreEqual(0, streams.Streams.Count);
    }

    [TestMethod]
    public async Task AddStream_APathHeldAlready_IsRefused()
    {
        await using var instance = Create();
        await RunAsync(instance, "add_stream", ("path", "/e"));

        StringAssert.Contains(await RefusalOfAsync(instance, "add_stream", ("path", "/e")), "already");
    }

    [TestMethod]
    public async Task AddEvent_ToAnOpenStream_AppendsItAndPublishesEventAddedWithItsBytes()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);
        await RunAsync(instance, "add_stream", ("path", "/e"), ("open", true));
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "add_event", ("path", "/e"), ("data", "hi"), ("id", "3"), ("event", "tick"));
        await RunAsync(instance, "add_event", ("path", "/e"), ("comment", "note"));

        Assert.IsTrue(streams.TryGet("/e", out var stream));
        CollectionAssert.AreEqual(new[] { "id: 3\nevent: tick\ndata: hi\n\n", ": note\n\n" }, stream.Items.Select(item => item.ToText()).ToArray());
        var changes = TestStoreChanges.Drain(subscription);
        CollectionAssert.AreEqual(new[] { "event_added", "event_added" }, changes.Select(change => change.Change.Text).ToArray());
        CollectionAssert.AreEqual(new long[] { "id: 3\nevent: tick\ndata: hi\n\n".Length, ": note\n\n".Length }, changes.Select(change => change.ByteCount!.Value).ToArray());
    }

    [TestMethod]
    public async Task AddEvent_WhatAnEventCannotHold_IsRefused()
    {
        await using var instance = Create();
        await RunAsync(instance, "add_stream", ("path", "/e"), ("open", true));

        StringAssert.Contains(await RefusalOfAsync(instance, "add_event", ("path", "/missing"), ("data", "x")), "No stream");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_event", ("path", "/e")), "data or comment");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_event", ("path", "/e"), ("data", "x"), ("comment", "y")), "not given with");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_event", ("path", "/e"), ("comment", "y"), ("id", "1")), "not given with");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_event", ("path", "/e"), ("comment", "y"), ("event", "t")), "not given with");
        StringAssert.Contains(await RefusalOfAsync(instance, "add_event", ("path", "/e"), ("data", "x"), ("id", "a\nb")), "line break");
    }

    [TestMethod]
    public async Task EndStream_EndsItPublishesEndedAndLaterAddEventIsRefused()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);
        await RunAsync(instance, "add_stream", ("path", "/e"), ("open", true));
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "end_stream", ("path", "/e"));

        Assert.IsTrue(streams.TryGet("/e", out var stream));
        Assert.IsTrue(stream.Ended);
        var changed = TestStoreChanges.Drain(subscription).Single();
        Assert.AreEqual(("ended", "/e", null), (changed.Change.Text, changed.Name, changed.ByteCount));
        StringAssert.Contains(await RefusalOfAsync(instance, "add_event", ("path", "/e"), ("data", "x")), "ended");
        StringAssert.Contains(await RefusalOfAsync(instance, "end_stream", ("path", "/missing")), "No stream");
    }

    [TestMethod]
    public async Task ListStreams_WritesEachStreamWithItsIdsRetryAndReaders()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);
        await RunAsync(instance, "add_stream", ("path", "/a"), ("text", "retry: 40\n\nid: 1\ndata: x\n\ndata: y\n\nid: 2\ndata: z\n\n"));
        await RunAsync(instance, "add_stream", ("path", "/b"), ("open", true));
        streams.TryGet("/b", out var b);
        Assert.IsNotNull(b);
        b.EnterReader();
        b.End();

        var writer = await RunAsync(instance, "list_streams");

        CollectionAssert.AreEqual(
            new[]
            {
                "streams[", "path=/a", "event_count=3", "open=False", "ended=False", "retry_ms=40", "readers=0", "ids=1\n2",
                "path=/b", "event_count=0", "open=True", "ended=True", "readers=1", "ids=", "]",
            },
            writer.Written);
    }

    [TestMethod]
    public async Task ReadConnections_WritesEachResponseWithHowItBeganAndWhereItStands()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);
        await RunAsync(instance, "add_stream", ("path", "/e"), ("text", "id: 1\ndata: x\n\n"));
        streams.TryGet("/e", out var stream);
        streams.BeginConnection(stream!, null, ServerSentEventResume.Fresh, 0);
        streams.BeginConnection(stream!, "1", ServerSentEventResume.AfterEvent, 1).Finish(ServerSentEventConnectionState.Finished);
        streams.BeginConnection(stream!, "zz", ServerSentEventResume.Restarted, 0).Finish(ServerSentEventConnectionState.Dropped);

        var writer = await RunAsync(instance, "read_connections");

        CollectionAssert.AreEqual(
            new[]
            {
                "connections[",
                "path=/e", "last_event_id=", "resumed=fresh", "first_event_index=0", "events_sent=0", "bytes_sent=0", "state=open",
                "path=/e", "last_event_id=1", "resumed=after-event", "first_event_index=1", "events_sent=0", "bytes_sent=0", "state=finished",
                "path=/e", "last_event_id=zz", "resumed=restarted", "first_event_index=0", "events_sent=0", "bytes_sent=0", "state=dropped",
                "]",
            },
            writer.Written);
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_DropKeepAndPutBackStreamsWithAddedEventsAndPublish()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);
        await RunAsync(instance, "add_stream", ("path", "/kept"), ("text", "data: a\n\n"), ("open", true), ("keep_on_reset", true));
        await RunAsync(instance, "add_stream", ("path", "/dropped"));
        await RunAsync(instance, "add_event", ("path", "/kept"), ("data", "b"));
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());
        var snapshot = await instance.Stores.TakeSnapshotAsync(Sse, TestContext.CancellationToken);

        await instance.Stores.ResetAsync(Sse, TestContext.CancellationToken);
        streams.TryGet("/kept", out var keptAfterReset);
        var droppedAfterReset = streams.TryGet("/dropped", out _);
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        Assert.AreEqual(1, keptAfterReset!.ItemCount);
        Assert.IsFalse(droppedAfterReset);
        Assert.IsTrue(streams.TryGet("/dropped", out _));
        streams.TryGet("/kept", out var keptAfterRestore);
        Assert.AreEqual(2, keptAfterRestore!.ItemCount);
        CollectionAssert.AreEqual(new[] { "reset", "restored" }, TestStoreChanges.Drain(subscription).Select(change => change.Change.Text).ToArray());
    }

    [TestMethod]
    public async Task RunOperation_AlreadyCancelled_ThrowsCancelledAndAddsNothing()
    {
        var streams = new ServerSentEventStreams();
        await using var instance = Create(streams);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => instance.Stores.RunOperationAsync(
                Sse, "add_stream", new Dictionary<string, StoreArgumentValue> { ["path"] = StoreArgumentValue.Text("/e") }, new TestStoreResultWriter(), cancelled.Token));

        Assert.AreEqual(0, streams.Streams.Count);
    }

    [TestMethod]
    public void For_NullArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ServerSentEventStoreRegistration.For(null!, new SurlEventStream(TimeProvider.System)));
        Assert.ThrowsExactly<ArgumentNullException>(() => ServerSentEventStoreRegistration.For(new ServerSentEventStreams(), null!));
    }
}
