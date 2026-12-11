using System.Text;
using Surl.Authentication;
using Surl.Content;
using Surl.Core;
using Surl.MailStore;
using Surl.MessageBus;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Each composed instance's stores, seeded, reset, snapshotted and restored through
/// <see cref="ComposedStores"/> (ADR-0124, decision 3; BL-805), over stores built without a server.
/// </summary>
[TestClass]
public sealed class ComposedStoresTests
{
    private const string SeededMessage = "Subject: seeded\r\n\r\nseeded through the stores\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task HasAccounts_AfterTheLastAccountIsRemoved_IsFalse()
    {
        await using var serving = await ComposeStoresAsync(withAccount: true);
        var stores = serving.Stores;

        Assert.IsTrue(stores.HasAccounts);
        Assert.IsTrue(stores.RemoveAccount("alice"));

        Assert.IsFalse(stores.HasAccounts);
    }

    [TestMethod]
    public async Task Stores_OneStoreAtATime_ResetsSnapshotsAndRestoresThatStoreAlone()
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        await using var serving = await ComposeStoresAsync(withAccount: true, files: files);
        var stores = serving.Stores;
        await SeedTextFileAsync(stores, "/kept.txt", "kept");
        await stores.SeedMailAsync("alice@example.com", Encoding.ASCII.GetBytes(SeededMessage), TestContext.CancellationToken);

        var mailSnapshot = await stores.TakeSnapshotAsync(StoreKind.Mail, TestContext.CancellationToken);
        await stores.ResetAsync(StoreKind.Mail, TestContext.CancellationToken);
        var afterReset = stores.Mail.TakeSnapshot().MessageCount;
        await stores.RestoreAsync(mailSnapshot, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { StoreName.Mail }, mailSnapshot.StoreNames.ToArray());
        Assert.AreEqual(0, afterReset);
        Assert.AreEqual(1, stores.Mail.TakeSnapshot().MessageCount);
        Assert.AreEqual(ContentEntryKind.File, EntryKindOf(files, "kept.txt"));
    }

    [TestMethod]
    public async Task Stores_RestoreAsync_RefusesAnotherInstancesSnapshotAndNone()
    {
        await using var first = await ComposeStoresAsync();
        await using var second = await ComposeStoresAsync();
        var snapshot = await first.Stores.TakeSnapshotAsync(TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => second.Stores.RestoreAsync(snapshot, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => second.Stores.RestoreAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Stores_AStoreNoInstanceHolds_IsOutOfRange()
    {
        await using var serving = await ComposeStoresAsync();

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => serving.Stores.ResetAsync((StoreKind)99, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => serving.Stores.TakeSnapshotAsync((StoreKind)99, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Stores_ASnapshotPastItsBound_IsRefusedNamingTheStoreThatPassedIt()
    {
        await using var serving = await ComposeStoresAsync(withAccount: true);
        var stores = serving.Stores;
        await SeedTextFileAsync(stores, "/ten.txt", "0123456789");
        await stores.SeedMailAsync("alice@example.com", Encoding.ASCII.GetBytes(SeededMessage), TestContext.CancellationToken);
        await stores.SeedPublishAsync(new BusMessage("t", "0123456789"u8.ToArray()) { Retain = true }, TestContext.CancellationToken);
        var mailBytes = stores.Mail.TakeSnapshot().ByteCount;

        var content = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => Bounded(stores, 9).TakeSnapshotAsync(TestContext.CancellationToken));
        var mail = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => Bounded(stores, 10 + mailBytes - 1).TakeSnapshotAsync(TestContext.CancellationToken));
        var bus = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => Bounded(stores, 10 + mailBytes).TakeSnapshotAsync(TestContext.CancellationToken));

        Assert.AreEqual(ComposedStores.DefaultMaxSnapshotBytes, stores.MaxSnapshotBytes);
        Assert.AreEqual(StoreName.Content, content.Store);
        Assert.AreEqual("Content: The snapshot would hold 10 bytes, more than the 9 it may hold.", content.Message);
        Assert.AreEqual(StoreName.Mail, mail.Store);
        Assert.AreEqual(StoreName.Bus, bus.Store);
        Assert.IsInstanceOfType<InvalidOperationException>(bus.InnerException);
    }

    [TestMethod]
    public async Task Stores_SeedEnqueueAsync_PutsTheMessageThroughTheQueuePath()
    {
        await using var serving = await ComposeStoresAsync();

        var outcome = await serving.Stores.SeedEnqueueAsync("absent", new BusMessage("t", "x"u8.ToArray()), TestContext.CancellationToken);

        Assert.AreEqual(MessageBusOutcome.UnknownQueue, outcome);
    }

    [TestMethod]
    public async Task Stores_AFifthRegisteredStore_IsResetSnapshottedAndRestoredAfterTheFour()
    {
        await using var serving = await ComposeStoresAsync();
        List<string> calls = [];
        var stores = WithFifthStore(serving.Stores, FifthStore(calls, byteCount: 7), ComposedStores.DefaultMaxSnapshotBytes);

        await stores.ResetAsync(TestContext.CancellationToken);
        var snapshot = await stores.TakeSnapshotAsync(TestContext.CancellationToken);
        await stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var fifthAlone = await stores.TakeSnapshotAsync(FifthStoreName, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "reset", "snapshot", "restore", "snapshot" }, calls);
        CollectionAssert.AreEqual(TestComposedStores.CoreStoreOrder.Append(FifthStoreName).ToArray(), stores.RegisteredStoreOrder.ToArray());
        CollectionAssert.AreEqual(stores.RegisteredStoreOrder.ToArray(), snapshot.StoreNames.ToArray());
        Assert.AreEqual(7, snapshot.ByteCount);
        Assert.AreEqual(7, fifthAlone.ByteCount);
    }

    [TestMethod]
    public async Task Stores_AFifthStoreCountsTowardTheBoundAndItsRefusalNamesIt()
    {
        await using var serving = await ComposeStoresAsync();
        List<string> calls = [];
        var bounded = WithFifthStore(serving.Stores, FifthStore(calls, byteCount: 7), 6);
        var refusing = WithFifthStore(serving.Stores, FifthStore(calls, byteCount: 0, refuses: true), ComposedStores.DefaultMaxSnapshotBytes);

        var past = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => bounded.TakeSnapshotAsync(TestContext.CancellationToken));
        var reset = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => refusing.ResetAsync(TestContext.CancellationToken));
        var snapshot = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => refusing.TakeSnapshotAsync(TestContext.CancellationToken));

        Assert.AreEqual(FifthStoreName, past.Store);
        Assert.AreEqual(FifthStoreName, reset.Store);
        Assert.AreEqual(FifthStoreName, snapshot.Store);
    }

    private static readonly StoreName FifthStoreName = new("fifth_store");

    private static DelegateStoreAdapter FifthStore(List<string> calls, long byteCount, bool refuses = false) =>
        new(
            FifthStoreName,
            _ => refuses ? throw new InvalidOperationException("no") : Record(calls, "reset"),
            (_, _) =>
            {
                if (refuses)
                {
                    throw new InvalidOperationException("no");
                }

                calls.Add("snapshot");
                return Task.FromResult(new TakenSnapshot(FifthStoreName, byteCount, _ => Record(calls, "restore")));
            });

    private static Task Record(List<string> calls, string call)
    {
        calls.Add(call);
        return Task.CompletedTask;
    }

    private static ComposedStores WithFifthStore(ComposedStores stores, DelegateStoreAdapter fifth, long maxSnapshotBytes) =>
        TestComposedStores.Create(stores.Content, stores.MetadataIndex, stores.Mail, stores.Bus, stores.Accounts, maxSnapshotBytes, [fifth]);

    private static ComposedStores Bounded(ComposedStores stores, long maxSnapshotBytes) =>
        TestComposedStores.Create(stores.Content, stores.MetadataIndex, stores.Mail, stores.Bus, stores.Accounts, maxSnapshotBytes);

    private static ContentEntryKind EntryKindOf(InMemoryContentFileSystem files, string name) =>
        files.GetEntryKind(Path.Join(InMemoryContentFileSystem.RootPath, name));

    private async Task<ContentUploadResult> SeedTextFileAsync(ComposedStores stores, string requestPath, string text)
    {
        using var contents = new MemoryStream(Encoding.ASCII.GetBytes(text));
        return await stores.SeedFileAsync(requestPath, contents, TestContext.CancellationToken);
    }

    private static Task<TestStoreInstance> ComposeStoresAsync(bool withAccount = false, InMemoryContentFileSystem? files = null) =>
        Task.FromResult(TestStoreInstance.Create(allowAnonymous: true, accounts: withAccount ? [new Account("alice", "secret")] : null, files: files));
}
