using System.Text;
using Surl.Authentication;
using Surl.Content;
using Surl.Core;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A chosen set of stores reset, snapshotted and restored through <see cref="ComposedStores"/>
/// (ADR-0195 decisions 2, 3 and 8; BL-2291), with no network.
/// </summary>
[TestClass]
public sealed class ComposedStoresChosenStoresTests
{
    private const string Message = "Subject: one\r\n\r\nbody\r\n";

    private static readonly StoreName[] ContentThenBus = [StoreName.Content, StoreName.Bus];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ASetOfStores_ChangesAndPublishesOnlyThoseNamed_InRegisteredOrderCountingEachOnce()
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        await using var serving = await ComposeAsync(files);
        var stores = serving.Stores;
        StoreName[] named = [StoreName.Bus, StoreName.Content, StoreName.Bus];
        await SeedEveryStoreAsync(stores, "/before.txt");
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        var snapshot = await stores.TakeSnapshotAsync(named, TestContext.CancellationToken);
        var publishedBySnapshot = Drain(subscription);
        await stores.ResetAsync(named, TestContext.CancellationToken);
        var reset = Drain(subscription);
        var fileAfterReset = EntryKindOf(files, "before.txt");
        var busBytesAfterReset = stores.Bus.TakeSnapshot().ByteCount;
        await stores.RestoreAsync(snapshot, [StoreKind.Bus, StoreKind.Content, StoreKind.Content], TestContext.CancellationToken);
        var restored = Drain(subscription);

        CollectionAssert.AreEqual(ContentThenBus, snapshot.StoreNames.ToArray());
        Assert.IsEmpty(publishedBySnapshot);
        CollectionAssert.AreEqual(
            new (StoreName, StoreChangeName)[] { (StoreKind.Content, StoreChange.Reset), (StoreKind.Bus, StoreChange.Reset) }, ChangesOf(reset));
        CollectionAssert.AreEqual(
            new (StoreName, StoreChangeName)[] { (StoreKind.Content, StoreChange.Restored), (StoreKind.Bus, StoreChange.Restored) }, ChangesOf(restored));
        Assert.AreEqual(ContentEntryKind.None, fileAfterReset);
        Assert.AreEqual(0, busBytesAfterReset);
        Assert.AreEqual(ContentEntryKind.File, EntryKindOf(files, "before.txt"));
        Assert.AreNotEqual(0, stores.Bus.TakeSnapshot().ByteCount);
        Assert.AreEqual(1, stores.Mail.TakeSnapshot().MessageCount);
        CollectionAssert.AreEqual(new[] { "alice", "bob" }, stores.Accounts.UserNames.ToArray());
    }

    [TestMethod]
    public async Task RestoreAsync_NamingSomeOfAWholeSnapshot_RestoresOnlyThose()
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        await using var serving = await ComposeAsync(files);
        var stores = serving.Stores;
        await SeedEveryStoreAsync(stores, "/before.txt");
        var whole = await stores.TakeSnapshotAsync(TestContext.CancellationToken);
        await stores.ResetAsync(TestContext.CancellationToken);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await stores.RestoreAsync(whole, [StoreKind.Bus], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new (StoreName, StoreChangeName)[] { (StoreKind.Bus, StoreChange.Restored) }, ChangesOf(Drain(subscription)));
        Assert.AreEqual(ContentEntryKind.None, EntryKindOf(files, "before.txt"));
        Assert.AreEqual(0, stores.Mail.TakeSnapshot().MessageCount);
        CollectionAssert.AreEqual(new[] { "alice" }, stores.Accounts.UserNames.ToArray());
    }

    [TestMethod]
    public async Task AnEmptyOrNullSet_IsRefusedAndChangesNothing()
    {
        await using var serving = await ComposeAsync(new InMemoryContentFileSystem(TimeProvider.System));
        var stores = serving.Stores;
        await SeedEveryStoreAsync(stores, "/before.txt");
        var snapshot = await stores.TakeSnapshotAsync(TestContext.CancellationToken);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => stores.ResetAsync(Array.Empty<StoreName>(), TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => stores.TakeSnapshotAsync(Array.Empty<StoreName>(), TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => stores.RestoreAsync(snapshot, Array.Empty<StoreName>(), TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => stores.ResetAsync((IReadOnlyCollection<StoreName>)null!, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => stores.TakeSnapshotAsync((IReadOnlyCollection<StoreName>)null!, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => stores.RestoreAsync(snapshot, (IReadOnlyCollection<StoreName>)null!, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => stores.RestoreAsync(null!, [StoreKind.Mail], TestContext.CancellationToken));

        Assert.IsEmpty(Drain(subscription));
        Assert.AreEqual(1, stores.Mail.TakeSnapshot().MessageCount);
    }

    [TestMethod]
    public async Task RestoreAsync_NamingStoresOfAnotherInstancesSnapshot_IsRefused()
    {
        await using var first = await ComposeAsync(new InMemoryContentFileSystem(TimeProvider.System));
        await using var second = await ComposeAsync(new InMemoryContentFileSystem(TimeProvider.System));
        var snapshot = await first.Stores.TakeSnapshotAsync([StoreKind.Mail], TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => second.Stores.RestoreAsync(snapshot, [StoreKind.Mail], TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task AStoreNotHeld_IsRefusedNamingTheFirstInDeclarationOrderAndChangesNothing()
    {
        await using var serving = await ComposeAsync(new InMemoryContentFileSystem(TimeProvider.System));
        var stores = serving.Stores;
        await SeedEveryStoreAsync(stores, "/before.txt");
        var snapshot = await stores.TakeSnapshotAsync(TestContext.CancellationToken);
        StoreName[] named = [StoreName.Zones, StoreName.Mail, StoreName.Keyspace];
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        var reset = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => stores.ResetAsync(named, TestContext.CancellationToken));
        var taken = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => stores.TakeSnapshotAsync(named, TestContext.CancellationToken));
        var restored = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.RestoreAsync(snapshot, named, TestContext.CancellationToken));

        foreach (var refusal in new[] { reset, taken, restored })
        {
            Assert.AreEqual(StoreName.Keyspace, refusal.Store);
            Assert.AreEqual("Keyspace: This instance does not hold this store.", refusal.Message);
        }

        Assert.IsEmpty(Drain(subscription));
        Assert.AreEqual(1, stores.Mail.TakeSnapshot().MessageCount);
    }

    [TestMethod]
    public async Task RestoreAsync_AStoreNotInTheSnapshot_IsRefusedNamingTheFirstAndChangesNothing()
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        await using var serving = await ComposeAsync(files);
        var stores = serving.Stores;
        var snapshot = await stores.TakeSnapshotAsync([StoreKind.Content], TestContext.CancellationToken);
        await SeedEveryStoreAsync(stores, "/after.txt");
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        var refusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => stores.RestoreAsync(
            snapshot, [StoreKind.Bus, StoreKind.Content, StoreKind.Mail], TestContext.CancellationToken));

        Assert.AreEqual(StoreName.Mail, refusal.Store);
        Assert.AreEqual("Mail: The snapshot does not hold this store.", refusal.Message);
        Assert.IsEmpty(Drain(subscription));
        Assert.AreEqual(ContentEntryKind.File, EntryKindOf(files, "after.txt"));
    }

    [TestMethod]
    public async Task WithADataDirectory_AccountsAndSessionsAreControllableAndASetNamingContentIsRefused()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        disk.CreateDirectory(Path.GetFullPath("served"));
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "-u", "alice:secret", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { DataDirectoryFileSystem = disk, AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        var stores = serving.Stores;
        stores.AddAccount(new Account("bob", "builder"));
        StoreName[] named = [StoreName.Sessions, StoreName.Accounts];
        StoreName[] namingContent = [StoreName.Accounts, StoreName.Content];

        var snapshot = await stores.TakeSnapshotAsync(named, TestContext.CancellationToken);
        await stores.ResetAsync(named, TestContext.CancellationToken);
        var afterReset = stores.Accounts.UserNames.ToArray();
        var bobAfterReset = stores.ListMailboxes("bob").Outcome;
        await stores.RestoreAsync(snapshot, named, TestContext.CancellationToken);
        var resetRefusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.ResetAsync(namingContent, TestContext.CancellationToken));
        var snapshotRefusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.TakeSnapshotAsync(namingContent, TestContext.CancellationToken));
        var restoreRefusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.RestoreAsync(snapshot, namingContent, TestContext.CancellationToken));

        CollectionAssert.AreEqual(new[] { StoreName.Accounts, StoreName.Sessions }, snapshot.StoreNames.ToArray());
        CollectionAssert.AreEqual(new[] { "alice" }, afterReset);
        Assert.AreEqual(ComposedReadOutcome.NotFound, bobAfterReset);
        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("bob").Outcome);
        CollectionAssert.AreEqual(new[] { "alice", "bob" }, stores.Accounts.UserNames.ToArray());
        Assert.AreEqual(StoreName.Content, resetRefusal.Store);
        StringAssert.StartsWith(resetRefusal.Message, "Content: the store could not be reset. ");
        Assert.AreEqual(StoreName.Content, snapshotRefusal.Store);
        Assert.AreEqual("Content: The snapshot does not hold this store.", restoreRefusal.Message);
    }

    private async Task<ComposedServing> ComposeAsync(InMemoryContentFileSystem files)
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("-u", "alice:secret", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { ContentWithoutDataDirectory = files },
            TestContext.CancellationToken);
        return start.Serving!;
    }

    // One file, one message to alice, one retained bus message and the account bob.
    private async Task SeedEveryStoreAsync(ComposedStores stores, string requestPath)
    {
        using var contents = new MemoryStream("seeded"u8.ToArray());
        await stores.SeedFileAsync(requestPath, contents, TestContext.CancellationToken);
        await stores.SeedMailAsync("alice@example.com", Encoding.ASCII.GetBytes(Message), TestContext.CancellationToken);
        await stores.SeedPublishAsync(new BusMessage("t", "retained"u8.ToArray()) { Retain = true }, TestContext.CancellationToken);
        stores.AddAccount(new Account("bob", "builder") { Schemes = new HashSet<string> { "http" } });
    }

    private static ContentEntryKind EntryKindOf(InMemoryContentFileSystem files, string name) =>
        files.GetEntryKind(Path.Join(InMemoryContentFileSystem.RootPath, name));

    private static (StoreName, StoreChangeName)[] ChangesOf(IEnumerable<StoreChangedEvent> changes) =>
        [.. changes.Select(changed => (changed.Store, changed.Change))];

    private static List<StoreChangedEvent> Drain(SurlEventSubscription subscription)
    {
        List<StoreChangedEvent> changes = [];
        while (subscription.TryRead(out var next))
        {
            if (next is StoreChangedEvent changed)
            {
                changes.Add(changed);
            }
        }

        return changes;
    }
}
