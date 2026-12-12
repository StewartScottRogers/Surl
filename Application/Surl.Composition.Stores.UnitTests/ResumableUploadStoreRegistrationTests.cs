using System.Text;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>uploads</c> store (ADR-0221 decisions 8 and 10) over a book made directly, with no server started (BL-2814): seeded,
/// listed, read, cancelled and expired through its generic operations, reset, snapshotted and restored with the instance, and
/// publishing no staged byte.
/// </summary>
[TestClass]
public sealed class ResumableUploadStoreRegistrationTests
{
    private static readonly StoreName UploadsName = new("uploads");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceHoldingUploads_ListsTheSixOperationsWithTheirKinds()
    {
        await using var run = Create();

        var uploads = run.Instance.Stores.DescribeStores().Single(store => store.Store == UploadsName);

        CollectionAssert.AreEqual(
            new[] { "seed_upload", "list_uploads", "read_upload", "cancel_upload", "expire_uploads", "clear" },
            uploads.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.List, StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.Seed },
            uploads.Operations.Select(operation => operation.Kind).ToArray());
    }

    [TestMethod]
    public async Task SeedUpload_TextBytes_StagesThemReportsUrlAndOffsetAndPublishesSeededWithNoBytes()
    {
        await using var run = Create();
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        var reported = await RunAsync(run, "seed_upload", Args(("path", Text("/a.bin")), ("length", Integer(10)), ("bytes", Bytes("secret")), ("metadata", Text("filename Yi5iaW4="))));

        Assert.HasCount(2, reported);
        StringAssert.StartsWith(reported[0], "url=/.surl-uploads/");
        Assert.AreEqual("offset=6", reported[1]);
        var state = run.Book.Find(reported[0]["url=/.surl-uploads/".Length..])!;
        Assert.AreEqual("tus", state.Protocol);
        Assert.AreEqual("filename Yi5iaW4=", state.Metadata);
        Assert.AreEqual("secret", Encoding.UTF8.GetString(run.Book.ReadStaged(state.Id)!));
        Assert.IsTrue(subscription.TryRead(out var published));
        var change = (StoreChangedEvent)published!;
        Assert.AreEqual(UploadsName, change.Store);
        Assert.AreEqual(StoreChange.Seeded, change.Change);
        Assert.AreEqual(state.Url, change.Name);
        Assert.AreEqual(6L, change.ByteCount);
        Assert.DoesNotContain("secret", change.Name);
    }

    [TestMethod]
    public async Task SeedUpload_Base64BytesAndTheDraftProtocolWithNoBytes_AreStagedAsGiven()
    {
        await using var run = Create();

        await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(10)), ("bytes", Bytes(Convert.ToBase64String("hey"u8))), ("base64", Flag(true)), ("protocol", Text("draft"))));
        await RunAsync(run, "seed_upload", Args(("path", Text("/b")), ("length", Integer(3))));

        var states = run.Book.Snapshot();
        Assert.AreEqual("hey", Encoding.UTF8.GetString(states[0].StagedBytes));
        Assert.AreEqual("draft", states[0].State.Protocol);
        Assert.AreEqual(0L, states[1].State.Offset);
    }

    [TestMethod]
    public async Task SeedUpload_TheSameSeed_GivesTheSameUrlEveryRun()
    {
        await using var first = Create();
        await using var second = Create();

        var firstUrl = (await RunAsync(first, "seed_upload", Args(("path", Text("/a")), ("length", Integer(3)))))[0];
        var secondUrl = (await RunAsync(second, "seed_upload", Args(("path", Text("/a")), ("length", Integer(3)))))[0];

        Assert.AreEqual(firstUrl, secondUrl);
    }

    [TestMethod]
    [DataRow("a", 3, "x", false, "tus", "The path must begin with a slash.")]
    [DataRow("/a", 3, "x", false, "ftp", "The protocol must be tus or draft.")]
    [DataRow("/a", 0, "", false, "tus", "The length must be 1 or more")]
    [DataRow("/a", 3, "abc", false, "tus", "The length must be 1 or more")]
    [DataRow("/a", 9, "!!!", true, "tus", "The bytes are not base64 text.")]
    public async Task SeedUpload_ArgumentsTheBookCannotHold_AreTheStoresRefusalAndAddNothing(string path, long length, string bytes, bool base64, string protocol, string reason)
    {
        await using var run = Create();

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(run, "seed_upload", Args(("path", Text(path)), ("length", Integer(length)), ("bytes", Bytes(bytes)), ("base64", Flag(base64)), ("protocol", Text(protocol)))));

        StringAssert.StartsWith(refusal.Message, reason);
        Assert.IsEmpty(run.Book.Ids);
    }

    [TestMethod]
    public async Task SeedUpload_WhenSixtyFourAreInProgress_IsRefused()
    {
        await using var run = Create();
        for (var number = 0; number < ResumableUploads.MaxUploads; number++)
        {
            await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(3))));
        }

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(3)))));

        Assert.AreEqual("64 uploads are in progress.", refusal.Message);
    }

    [TestMethod]
    public async Task SeedUpload_BytesPastTheStagingLimit_AreRefusedAndTheUploadIsNotKept()
    {
        await using var run = Create(stagedByteLimit: 2);

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(9)), ("bytes", Bytes("abc")))));

        StringAssert.StartsWith(refusal.Message, "The bytes would take the staged bytes");
        Assert.IsEmpty(run.Book.Ids);
    }

    [TestMethod]
    public async Task ListUploads_TwoUploads_ListsThemInOrderWithoutBytes()
    {
        var clock = new ManualTimeProvider();
        await using var run = Create(clock);
        await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(5)), ("bytes", Bytes("ab"))));
        await RunAsync(run, "seed_upload", Args(("path", Text("/b")), ("length", Integer(7)), ("protocol", Text("draft"))));

        var listed = await RunAsync(run, "list_uploads", Args());

        var expires = clock.GetUtcNow().Add(TimeSpan.FromMinutes(5)).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual("uploads[", listed[0]);
        Assert.AreEqual("path=/a", listed[2]);
        Assert.AreEqual("protocol=tus", listed[3]);
        Assert.AreEqual("offset=2", listed[4]);
        Assert.AreEqual("length=5", listed[5]);
        Assert.AreEqual($"expires_at={expires}", listed[6]);
        Assert.AreEqual("path=/b", listed[8]);
        Assert.AreEqual("protocol=draft", listed[9]);
        Assert.AreEqual("]", listed[^1]);
    }

    [TestMethod]
    public async Task ListUploads_AfterTheLifetimeElapsed_DropsAndPublishesExpired()
    {
        var clock = new ManualTimeProvider();
        await using var run = Create(clock);
        var url = (await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(5)))))[0]["url=".Length..];
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());
        clock.Advance(TimeSpan.FromMinutes(6));

        var listed = await RunAsync(run, "list_uploads", Args());

        CollectionAssert.AreEqual(new[] { "uploads[", "]" }, listed);
        Assert.IsTrue(subscription.TryRead(out var published));
        var change = (StoreChangedEvent)published!;
        Assert.AreEqual(url, change.Name);
        Assert.AreEqual("expired", change.Change.ToString());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ReadUpload_ByUrlOrId_ReportsTheStateAndTheStagedBytesAsBase64(bool byUrl)
    {
        await using var run = Create();
        var url = (await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(5)), ("bytes", Bytes("ab")))))[0]["url=".Length..];

        var read = await RunAsync(run, "read_upload", Args(("id", Text(byUrl ? url : url[ResumableUploadState.UrlPrefix.Length..]))));

        Assert.AreEqual($"url={url}", read[0]);
        Assert.AreEqual("truncated=False", read[^2]);
        Assert.AreEqual($"bytes_base64={Convert.ToBase64String("ab"u8)}", read[^1]);
    }

    [TestMethod]
    public async Task ReadUpload_MoreThanOneMebibyteStaged_GivesTheFirstMebibyteAndSaysTruncated()
    {
        await using var run = Create();
        var url = (await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(3_000_000)), ("bytes", Bytes(new string('x', 1024 * 1024 + 5))))))[0]["url=".Length..];

        var read = await RunAsync(run, "read_upload", Args(("id", Text(url))));

        Assert.AreEqual("truncated=True", read[^2]);
        Assert.AreEqual(1024 * 1024, Convert.FromBase64String(read[^1]["bytes_base64=".Length..]).Length);
    }

    [TestMethod]
    [DataRow("read_upload")]
    [DataRow("cancel_upload")]
    public async Task ReadAndCancelUpload_NoSuchUpload_AreRefused(string operation)
    {
        await using var run = Create();

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(run, operation, Args(("id", Text("nope")))));

        Assert.AreEqual("There is no such upload.", refusal.Message);
    }

    [TestMethod]
    public async Task CancelUpload_AnUpload_RemovesItAndPublishesCancelled()
    {
        await using var run = Create();
        var url = (await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(5)))))[0]["url=".Length..];
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(run, "cancel_upload", Args(("id", Text(url))));

        Assert.IsEmpty(run.Book.Ids);
        Assert.IsTrue(subscription.TryRead(out var published));
        Assert.AreEqual(url, ((StoreChangedEvent)published!).Name);
        Assert.AreEqual("cancelled", ((StoreChangedEvent)published).Change.ToString());
    }

    [TestMethod]
    [DataRow("expire_uploads", "expired")]
    [DataRow("clear", "cancelled")]
    public async Task ExpireUploadsAndClear_EveryUpload_AreRemovedAndEachIsPublished(string operation, string change)
    {
        await using var run = Create();
        await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(5))));
        await RunAsync(run, "seed_upload", Args(("path", Text("/b")), ("length", Integer(5))));
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(run, operation, Args());

        Assert.IsEmpty(run.Book.Ids);
        Assert.IsTrue(subscription.TryRead(out var first));
        Assert.IsTrue(subscription.TryRead(out var second));
        Assert.AreEqual(change, ((StoreChangedEvent)first!).Change.ToString());
        Assert.AreEqual(change, ((StoreChangedEvent)second!).Change.ToString());
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheUploadsStore_EmptyAndPutBackBytesProtocolMetadataAndExpiry()
    {
        var clock = new ManualTimeProvider();
        await using var run = Create(clock);
        await RunAsync(run, "seed_upload", Args(("path", Text("/a")), ("length", Integer(9)), ("bytes", Bytes("abc")), ("protocol", Text("draft")), ("metadata", Text("m"))));
        var before = run.Book.Snapshot().Single();
        var snapshot = await run.Instance.Stores.TakeSnapshotAsync(UploadsName, TestContext.CancellationToken);
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await run.Instance.Stores.ResetAsync(UploadsName, TestContext.CancellationToken);
        var afterReset = run.Book.Ids.Count;
        await run.Instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        Assert.AreEqual(0, afterReset);
        Assert.AreEqual(3L, snapshot.ByteCount);
        var restored = run.Book.Snapshot().Single();
        Assert.AreEqual(before.State, restored.State);
        CollectionAssert.AreEqual(before.StagedBytes, restored.StagedBytes);
        Assert.IsTrue(subscription.TryRead(out var reset));
        Assert.IsTrue(subscription.TryRead(out var restoredEvent));
        Assert.AreEqual(StoreChange.Reset, ((StoreChangedEvent)reset!).Change);
        Assert.AreEqual(StoreChange.Restored, ((StoreChangedEvent)restoredEvent!).Change);
    }

    [TestMethod]
    public async Task For_NullArguments_Throw()
    {
        await using var run = Create();
        var identifiers = new SeededIdentifierRandom(5).ForServer("uploads");

        Assert.ThrowsExactly<ArgumentNullException>(() => ResumableUploadStoreRegistration.For(null!, TimeProvider.System, identifiers, run.Instance.Events));
        Assert.ThrowsExactly<ArgumentNullException>(() => ResumableUploadStoreRegistration.For(run.Book, null!, identifiers, run.Instance.Events));
        Assert.ThrowsExactly<ArgumentNullException>(() => ResumableUploadStoreRegistration.For(run.Book, TimeProvider.System, null!, run.Instance.Events));
        Assert.ThrowsExactly<ArgumentNullException>(() => ResumableUploadStoreRegistration.For(run.Book, TimeProvider.System, identifiers, null!));
    }

    [TestMethod]
    public async Task RunOperation_ACancelledToken_Throws()
    {
        await using var run = Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var operation = ResumableUploadStoreRegistration.Operations(run.Book, TimeProvider.System, new SeededIdentifierRandom(5).ForServer("uploads"), run.Instance.Events).Single(candidate => candidate.Name == "clear");

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => operation.RunAsync(StoreArgumentValues.Check(operation, new Dictionary<string, StoreArgumentValue>()), new TestStoreResultWriter(), cancelled.Token));
    }

    private static StoreArgumentValue Text(string value) => StoreArgumentValue.Text(value);

    private static StoreArgumentValue Integer(long value) => StoreArgumentValue.Integer(value);

    private static StoreArgumentValue Flag(bool value) => StoreArgumentValue.Flag(value);

    private static StoreArgumentValue Bytes(string value) => StoreArgumentValue.Bytes(Encoding.UTF8.GetBytes(value));

    private static Dictionary<string, StoreArgumentValue> Args(params (string Name, StoreArgumentValue Value)[] given) =>
        given.ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal);

    private Running Create(TimeProvider? clock = null, long stagedByteLimit = ResumableUploads.MaxStagedBytes)
    {
        var time = clock ?? TimeProvider.System;
        var book = new ResumableUploads(TimeSpan.FromMinutes(5), stagedByteLimit);
        var instance = TestStoreInstance.Create(
            allowAnonymous: true,
            timeProvider: time,
            additionalStoresOverEvents: [events => ResumableUploadStoreRegistration.For(book, time, new SeededIdentifierRandom(5).ForServer("uploads"), events)]);
        return new Running(instance, book);
    }

    private async Task<string[]> RunAsync(Running run, string operation, Dictionary<string, StoreArgumentValue> given)
    {
        var writer = new TestStoreResultWriter();
        await run.Instance.Stores.RunOperationAsync(UploadsName, operation, given, writer, TestContext.CancellationToken);
        return [.. writer.Written];
    }

    private sealed record Running(TestStoreInstance Instance, ResumableUploads Book) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Instance.DisposeAsync();
    }
}
