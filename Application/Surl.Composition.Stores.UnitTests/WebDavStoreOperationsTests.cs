using System.Net;
using System.Text;
using Surl.Content;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.WebDav;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>webdav</c> store (ADR-0213 decision 6) over a state made directly, with no server started (BL-2786): seeded and read
/// back through its generic operations, reset, snapshotted and restored with the instance, following what other protocols do to the
/// content, and publishing no token and no property value.
/// </summary>
[TestClass]
public sealed class WebDavStoreOperationsTests
{
    private static readonly StoreName WebDavName = new("webdav");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceHoldingWebDav_ListsTheFiveOperationsWithTheirKindsAfterContent()
    {
        await using var run = Create();

        var webDav = run.Instance.Stores.DescribeStores().Single(store => store.Store == WebDavName);

        CollectionAssert.AreEqual(
            new[] { "set_property", "list_properties", "list_locks", "release_lock", "clear" },
            webDav.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.List, StoreOperationKind.Seed, StoreOperationKind.Seed },
            webDav.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(new[] { "path", "namespace", "name", "value" }, webDav.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
        CollectionAssert.AreEqual(new[] { StoreName.Content }, run.Instance.Stores.RegisteredStoreOrder.Take(1).ToArray());
        Assert.IsTrue(run.Instance.Stores.RegisteredStoreOrder.ToList().IndexOf(WebDavName) > 0);
    }

    [TestMethod]
    public async Task RunOperationAsync_SetProperty_SeedsAPropertyListsItAndPublishesSeededWithNoValue()
    {
        await using var run = Create();
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(run, "set_property", ("path", "/a b.txt"), ("namespace", "urn:t"), ("name", "tag"), ("value", "secret-value"));

        CollectionAssert.AreEqual(
            new[] { "properties[", "namespace=urn:t", "name=tag", "value=secret-value", "]" },
            await ReadAsync(run, "list_properties", ("path", "/a b.txt")));
        Assert.IsTrue(subscription.TryRead(out var published));
        var change = (StoreChangedEvent)published!;
        Assert.AreEqual(WebDavName, change.Store);
        Assert.AreEqual(StoreChange.Seeded, change.Change);
        Assert.AreEqual("/a b.txt", change.Name);
        Assert.DoesNotContain("secret-value", string.Join('|', change.Name, change.PreviousName));
    }

    [TestMethod]
    public async Task RunOperationAsync_SetPropertyWithNoValue_HoldsAnEmptyValue()
    {
        await using var run = Create();

        await RunAsync(run, "set_property", ("path", "/"), ("namespace", "urn:t"), ("name", "tag"));

        CollectionAssert.AreEqual(
            new[] { "properties[", "namespace=urn:t", "name=tag", "value=", "]" },
            await ReadAsync(run, "list_properties", ("path", "/")));
    }

    [TestMethod]
    [DataRow("path", "a.txt", "The path must begin with a slash.")]
    [DataRow("namespace", "", "The namespace must be given and must not be DAV:")]
    [DataRow("namespace", "DAV:", "The namespace must be given and must not be DAV:")]
    [DataRow("name", "a:b", "The name must be an XML name without a colon.")]
    [DataRow("value", "tooBig", "The property is over 8192 bytes")]
    public async Task RunOperationAsync_SetPropertyTheStateRefuses_IsTheStoresRefusalAndAddsNothing(string argument, string value, string reason)
    {
        await using var run = Create();
        var given = new Dictionary<string, string> { ["path"] = "/a", ["namespace"] = "urn:t", ["name"] = "tag" };
        given[argument] = value == "tooBig" ? new string('x', WebDavState.MaxValueBytes) : value;

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(run, "set_property", [.. given.Select(pair => (pair.Key, pair.Value))]));

        StringAssert.StartsWith(refusal.Message, reason);
        CollectionAssert.AreEqual(new[] { "properties[", "]" }, await ReadAsync(run, "list_properties", ("path", "/a")));
    }

    [TestMethod]
    public async Task ListLocksAndReleaseLock_AStuckLock_IsListedWithItsTokenAndFreedByIt()
    {
        await using var run = Create(new ManualTimeProvider());
        run.State.Locks.TryGrant("/a%20b", true, true, null, "alice", 90, out WebDavLock? held);
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        string[] listed = await ReadAsync(run, "list_locks");
        await RunAsync(run, "release_lock", ("token", held!.Token));

        CollectionAssert.AreEqual(
            new[] { "locks[", $"token={held.Token}", "path=/a b", "exclusive=True", "deep=True", "account=alice", "remaining_seconds=90", "]" },
            listed);
        CollectionAssert.AreEqual(new[] { "locks[", "]" }, await ReadAsync(run, "list_locks"));
        Assert.IsTrue(subscription.TryRead(out var published));
        var change = (StoreChangedEvent)published!;
        Assert.AreEqual(StoreChange.Deleted, change.Change);
        Assert.DoesNotContain(held.Token, change.Name);
        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(run, "release_lock", ("token", held.Token)));
        Assert.AreEqual("There is no lock with that token.", refusal.Message);
    }

    [TestMethod]
    public async Task Clear_DropsEveryPropertyAndLockAndPublishesDeletedPerPath()
    {
        await using var run = Create();
        await RunAsync(run, "set_property", ("path", "/a"), ("namespace", "urn:t"), ("name", "tag"));
        run.State.Locks.TryGrant("/b", true, false, null, null, 60, out _);
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(run, "clear");

        CollectionAssert.AreEqual(new[] { "properties[", "]" }, await ReadAsync(run, "list_properties", ("path", "/a")));
        CollectionAssert.AreEqual(new[] { "locks[", "]" }, await ReadAsync(run, "list_locks"));
        Assert.IsTrue(subscription.TryRead(out var first));
        Assert.IsTrue(subscription.TryRead(out var second));
        CollectionAssert.AreEquivalent(new[] { "/a", "/b" }, new[] { first, second }.Select(change => ((StoreChangedEvent)change!).Name).ToArray());
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheWebDavStore_EmptyAndPutBackPropertiesAndLocksAndDropAnExpiredLock()
    {
        var clock = new ManualTimeProvider();
        await using var run = Create(clock);
        await RunAsync(run, "set_property", ("path", "/a"), ("namespace", "urn:t"), ("name", "tag"), ("value", "v"));
        run.State.Locks.TryGrant("/a", false, false, null, "alice", 60, out WebDavLock? soon);
        run.State.Locks.TryGrant("/a", false, false, null, "alice", 3000, out WebDavLock? later);
        var snapshot = await run.Instance.Stores.TakeSnapshotAsync(WebDavName, TestContext.CancellationToken);
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await run.Instance.Stores.ResetAsync(WebDavName, TestContext.CancellationToken);
        string[] afterReset = await ReadAsync(run, "list_locks");
        clock.Advance(TimeSpan.FromSeconds(120));
        await run.Instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "locks[", "]" }, afterReset);
        Assert.HasCount(1, run.State.PropertiesOf("/a"));
        CollectionAssert.AreEqual(new[] { later!.Token }, run.State.Locks.All().Select(held => held.Token).ToArray());
        Assert.AreNotEqual(soon!.Token, later.Token);
        var published = new List<StoreChangedEvent>();
        while (subscription.TryRead(out var next))
        {
            published.Add((StoreChangedEvent)next!);
        }

        Assert.AreEqual(StoreChange.Reset, published[0].Change);
        Assert.AreEqual(StoreChange.Restored, published[^1].Change);
        Assert.IsTrue(snapshot.ByteCount > 0);
    }

    [TestMethod]
    public async Task Follow_AnotherProtocolsDeleteOfAFile_DropsItsPropertiesAndLocksAndIsIdempotent()
    {
        await using var run = Create();
        await SeedFileAsync(run, "/f.txt");
        await RunAsync(run, "set_property", ("path", "/f.txt"), ("namespace", "urn:t"), ("name", "tag"));
        run.State.Locks.TryGrant("/f.txt", true, false, null, null, 60, out _);

        await run.Instance.Stores.DeleteFileAsync("/f.txt");
        string[] properties = await ReadAsync(run, "list_properties", ("path", "/f.txt"));
        run.Follower.Drain();

        CollectionAssert.AreEqual(new[] { "properties[", "]" }, properties);
        Assert.IsEmpty(run.State.Locks.All());
    }

    [TestMethod]
    public async Task Follow_ADeletedPathThatExistsAgain_KeepsItsProperties()
    {
        await using var run = Create();
        await SeedFileAsync(run, "/f.txt");
        await RunAsync(run, "set_property", ("path", "/f.txt"), ("namespace", "urn:t"), ("name", "tag"));

        await run.Instance.Stores.DeleteFileAsync("/f.txt");
        await SeedFileAsync(run, "/f.txt");
        run.Follower.Drain();

        Assert.HasCount(1, run.State.PropertiesOf("/f.txt"));
    }

    [TestMethod]
    public async Task Follow_AnotherProtocolsRename_MovesThePropertiesAndDropsTheLocksOfTheOldPath()
    {
        await using var run = Create();
        await SeedFileAsync(run, "/new.txt");
        await RunAsync(run, "set_property", ("path", "/old.txt"), ("namespace", "urn:t"), ("name", "tag"));
        run.State.Locks.TryGrant("/old.txt", true, false, null, null, 60, out _);

        PublishRename(run, "/old.txt", "/new.txt");
        string[] moved = await ReadAsync(run, "list_properties", ("path", "/new.txt"));

        Assert.AreEqual(5, moved.Length);
        Assert.IsEmpty(run.State.PropertiesOf("/old.txt"));
        Assert.IsEmpty(run.State.Locks.All());
    }

    [TestMethod]
    public async Task Follow_ARenameWhoseSourceExistsAgain_ChangesNothing()
    {
        await using var run = Create();
        await SeedFileAsync(run, "/old.txt");
        await SeedFileAsync(run, "/new.txt");
        await RunAsync(run, "set_property", ("path", "/old.txt"), ("namespace", "urn:t"), ("name", "tag"));
        PublishRename(run, "/old.txt", "/new.txt");

        run.Follower.Drain();

        Assert.HasCount(1, run.State.PropertiesOf("/old.txt"));
        Assert.IsEmpty(run.State.PropertiesOf("/new.txt"));
    }

    [TestMethod]
    public async Task Follow_AContentChangeThatIsNeitherADeleteNorARename_IsIgnored()
    {
        await using var run = Create();
        await RunAsync(run, "set_property", ("path", "/f.txt"), ("namespace", "urn:t"), ("name", "tag"));

        await SeedFileAsync(run, "/f.txt");
        run.Follower.Drain();

        Assert.HasCount(1, run.State.PropertiesOf("/f.txt"));
    }

    [TestMethod]
    public async Task Follow_ARefusedContentPath_CountsAsGone()
    {
        await using var run = Create();
        await RunAsync(run, "set_property", ("path", "/a/b"), ("namespace", "urn:t"), ("name", "tag"));

        run.Instance.Events.Publish(new StoreChangedEvent(StoreKind.Content, StoreChange.Deleted, "/a/../b", null, null));
        run.Follower.Drain();

        Assert.HasCount(1, run.State.PropertiesOf("/a/b"));
    }

    [TestMethod]
    public async Task Follow_AFolderDeleted_DropsThePropertiesUnderIt()
    {
        await using var run = Create();
        await RunAsync(run, "set_property", ("path", "/d/f.txt"), ("namespace", "urn:t"), ("name", "tag"));

        run.Instance.Events.Publish(new StoreChangedEvent(StoreKind.Content, StoreChange.Deleted, "/d", null, null));
        run.Follower.Drain();

        Assert.IsEmpty(run.State.PropertiesOf("/d/f.txt"));
    }

    [TestMethod]
    public async Task Constructors_NullArguments_Throw()
    {
        await using var run = Create();
        var content = run.Instance.Content;

        Assert.ThrowsExactly<ArgumentNullException>(() => new WebDavContentFollower(null!, run.Instance.Events, content));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WebDavContentFollower(run.State, null!, content));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WebDavContentFollower(run.State, run.Instance.Events, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => WebDavStoreRegistration.For(null!, run.Instance.Events, run.Follower));
        Assert.ThrowsExactly<ArgumentNullException>(() => WebDavStoreRegistration.For(run.State, null!, run.Follower));
        Assert.ThrowsExactly<ArgumentNullException>(() => WebDavStoreRegistration.For(run.State, run.Instance.Events, null!));
    }

    [TestMethod]
    public async Task DisposeAsync_AFollower_StopsFollowingContentChanges()
    {
        await using var run = Create();
        await RunAsync(run, "set_property", ("path", "/d"), ("namespace", "urn:t"), ("name", "tag"));

        await run.Follower.DisposeAsync();
        run.Instance.Events.Publish(new StoreChangedEvent(StoreKind.Content, StoreChange.Deleted, "/d", null, null));
        run.Follower.Drain();

        Assert.HasCount(1, run.State.PropertiesOf("/d"));
    }

    [TestMethod]
    public async Task RunOperationAsync_ACancelledToken_Throws()
    {
        await using var run = Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var operation = WebDavStoreRegistration.Operations(run.State, run.Follower).Single(candidate => candidate.Name == "clear");

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => operation.RunAsync(StoreArgumentValues.Check(operation, new Dictionary<string, StoreArgumentValue>()), new TestStoreResultWriter(), cancelled.Token));
    }

    [TestMethod]
    public async Task Publish_AProppatchAndALockOfARequest_CarryItsExchangeId()
    {
        await using var run = Create();
        var content = WritableContent();
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        new ProppatchAnswerer(content, run.State).Answer(RequestOf(7, "/readme.txt", SetTag));
        await new LockAnswerer(content, run.State).AnswerAsync(RequestOf(8, "/readme.txt", ExclusiveLock), TestContext.CancellationToken);

        CollectionAssert.AreEqual(new long?[] { 7, 8 }, WebDavExchangeIds(subscription));
    }

    [TestMethod]
    public async Task Publish_ALockRefreshedAndUnlockedByRequests_CarryTheirExchangeIds()
    {
        await using var run = Create();
        var content = WritableContent();
        await new LockAnswerer(content, run.State).AnswerAsync(RequestOf(1, "/readme.txt", ExclusiveLock), TestContext.CancellationToken);
        var token = run.State.Locks.All().Single().Token;
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await new LockAnswerer(content, run.State).AnswerAsync(RequestOf(2, "/readme.txt") with { IfField = $"(<{token}>)" }, TestContext.CancellationToken);
        new UnlockAnswerer(content, run.State).Answer(RequestOf(3, "/readme.txt") with { LockTokenField = $"<{token}>" });

        CollectionAssert.AreEqual(new long?[] { 2, 3 }, WebDavExchangeIds(subscription));
    }

    [TestMethod]
    public async Task Publish_ACopyAMoveAndADeleteOfARequest_CarryTheirExchangeIds()
    {
        await using var run = Create();
        var content = WritableContent();
        new ProppatchAnswerer(content, run.State).Answer(RequestOf(1, "/readme.txt", SetTag));
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await new CopyMoveAnswerer(content, run.State).AnswerCopyAsync(RequestOf(2, "/readme.txt") with { DestinationField = "/copy.txt" }, TestContext.CancellationToken);
        await new CopyMoveAnswerer(content, run.State).AnswerMoveAsync(RequestOf(3, "/copy.txt") with { DestinationField = "/moved.txt" }, TestContext.CancellationToken);
        new DeleteAnswerer(content, run.State).Answer(RequestOf(4, "/moved.txt"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(new long?[] { 2, 3, 3, 4 }, WebDavExchangeIds(subscription));
    }

    [TestMethod]
    public async Task Publish_AContentChangeOfAnotherProtocolsExchange_CarriesThatExchangeId()
    {
        await using var run = Create();
        await RunAsync(run, "set_property", ("path", "/gone"), ("namespace", "urn:t"), ("name", "tag"));
        await RunAsync(run, "set_property", ("path", "/old"), ("namespace", "urn:t"), ("name", "tag"));
        run.State.Locks.TryGrant("/old", true, false, null, null, 60, out _);
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        run.Instance.Events.Publish(new StoreChangedEvent(StoreKind.Content, StoreChange.Deleted, "/gone", null, 5));
        run.Instance.Events.Publish(new StoreChangedEvent(StoreKind.Content, StoreChange.Renamed, "/new", null, 6) { PreviousName = "/old" });
        run.Follower.Drain();

        CollectionAssert.AreEqual(new long?[] { 5, 6, 6, 6 }, WebDavExchangeIds(subscription));
    }

    [TestMethod]
    public async Task Publish_ALockExpiringDuringARequest_CarriesNoExchangeId()
    {
        var clock = new ManualTimeProvider();
        await using var run = Create(clock);
        run.State.Locks.TryGrant("/readme.txt", true, false, null, null, 60, out _);
        clock.Advance(TimeSpan.FromSeconds(61));
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await new LockAnswerer(WritableContent(), run.State).AnswerAsync(RequestOf(9, "/readme.txt", ExclusiveLock), TestContext.CancellationToken);

        CollectionAssert.AreEqual(new long?[] { null, 9 }, WebDavExchangeIds(subscription));
    }

    private const string SetTag =
        "<D:propertyupdate xmlns:D=\"DAV:\" xmlns:t=\"urn:t\"><D:set><D:prop><t:tag>v</t:tag></D:prop></D:set></D:propertyupdate>";

    private const string ExclusiveLock =
        "<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockinfo>";

    private static ContentStore WritableContent()
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        using (var file = files.CreateFileForAsyncWrite(Path.Join(InMemoryContentFileSystem.RootPath, "readme.txt")))
        {
            file.Write("hello"u8);
        }

        return new ContentStore(InMemoryContentFileSystem.RootPath, files, new ContentExposureOptions { AllowUploads = true });
    }

    private WebDavRequest RequestOf(long exchangeId, string path, string? body = null)
    {
        var endPoint = new IPEndPoint(IPAddress.Loopback, 80);
        var exchange = new ExchangeContext(
            exchangeId, new ListenUrl("http", "127.0.0.1", 80), endPoint, endPoint, new RecordingExchangeLog(), TimeProvider.System, TestContext.CancellationToken);
        return new WebDavRequest(path, null, body is null ? [] : Encoding.UTF8.GetBytes(body), ContentCaller.ForExchange(exchange, null));
    }

    private static long?[] WebDavExchangeIds(SurlEventSubscription subscription)
    {
        var ids = new List<long?>();
        while (subscription.TryRead(out var next))
        {
            if (next is StoreChangedEvent changed && changed.Store == WebDavName)
            {
                ids.Add(changed.ExchangeId);
            }
        }

        return [.. ids];
    }

    private Running Create(TimeProvider? clock = null)
    {
        var time = clock ?? TimeProvider.System;
        var files = new InMemoryContentFileSystem(time);
        var state = new WebDavState(time, new SeededIdentifierRandom(5).ForServer("webdav"));
        WebDavContentFollower? follower = null;
        var instance = TestStoreInstance.Create(
            allowAnonymous: true,
            timeProvider: time,
            files: files,
            additionalStoresOverEvents:
            [
                events =>
                {
                    var content = new ContentStore(InMemoryContentFileSystem.RootPath, files, new ContentExposureOptions(), [], [], events, new FaultPlan());
                    follower = new WebDavContentFollower(state, events, content);
                    return WebDavStoreRegistration.For(state, events, follower);
                },
            ]);
        return new Running(instance, state, follower!);
    }

    private async Task SeedFileAsync(Running run, string path)
    {
        await using var contents = new MemoryStream(Encoding.ASCII.GetBytes("x"));
        Assert.AreEqual(ContentUploadResult.Written, await run.Instance.Stores.SeedFileAsync(path, contents, TestContext.CancellationToken));
    }

    // The content store publishes this when a protocol renames a file; the test's content store refuses a rename without
    // uploads allowed, so the change is published as the protocols' store would.
    private static void PublishRename(Running run, string from, string to) =>
        run.Instance.Events.Publish(new StoreChangedEvent(StoreKind.Content, StoreChange.Renamed, to, null, null) { PreviousName = from });

    private Task RunAsync(Running run, string operation, params (string Name, string Value)[] given) =>
        run.Instance.Stores.RunOperationAsync(
            WebDavName,
            operation,
            given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text(pair.Value), StringComparer.Ordinal),
            new TestStoreResultWriter(),
            TestContext.CancellationToken);

    private async Task<string[]> ReadAsync(Running run, string operation, params (string Name, string Value)[] given)
    {
        var writer = new TestStoreResultWriter();
        await run.Instance.Stores.RunOperationAsync(
            WebDavName,
            operation,
            given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text(pair.Value), StringComparer.Ordinal),
            writer,
            TestContext.CancellationToken);
        return [.. writer.Written];
    }

    private sealed record Running(TestStoreInstance Instance, WebDavState State, WebDavContentFollower Follower) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Instance.DisposeAsync();
    }
}
