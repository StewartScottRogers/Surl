using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <see cref="ComposedStores"/> keys its registrations, snapshots and refusals by <see cref="StoreName"/>
/// (ADR-0200 decision 1; BL-2462), so a store no <see cref="StoreKind"/> names is controlled like any other.
/// </summary>
[TestClass]
public sealed class ComposedStoresStoreNameTests
{
    private static readonly StoreName Calendar = new("calendar");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ASnapshot_WithAStoreNoStoreKindNames_ListsItInStoreNamesAndLeavesItOutOfStores()
    {
        await using var serving = await ComposeAsync();
        var stores = WithCalendar(serving.Stores, []);

        var snapshot = await stores.TakeSnapshotAsync(TestContext.CancellationToken);

        CollectionAssert.AreEqual(stores.RegisteredStoreOrder.ToArray(), snapshot.StoreNames.ToArray());
        CollectionAssert.AreEqual(new[] { StoreName.Content, StoreName.Mail, StoreName.Bus, StoreName.Accounts, Calendar }, snapshot.StoreNames.ToArray());
        CollectionAssert.AreEqual(new[] { StoreKind.Content, StoreKind.Mail, StoreKind.Bus, StoreKind.Accounts }, snapshot.Stores.ToArray());
    }

    [TestMethod]
    public async Task AStoreNoStoreKindNames_IsResetSnapshottedAndRestoredAloneByName()
    {
        await using var serving = await ComposeAsync();
        List<string> calls = [];
        var stores = WithCalendar(serving.Stores, calls);

        await stores.ResetAsync(Calendar, TestContext.CancellationToken);
        var snapshot = await stores.TakeSnapshotAsync(Calendar, TestContext.CancellationToken);
        await stores.RestoreAsync(snapshot, [Calendar], TestContext.CancellationToken);
        await stores.ResetAsync([Calendar], TestContext.CancellationToken);
        var chosen = await stores.TakeSnapshotAsync([Calendar], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "reset", "snapshot", "restore", "reset", "snapshot" }, calls);
        CollectionAssert.AreEqual(new[] { Calendar }, snapshot.StoreNames.ToArray());
        CollectionAssert.AreEqual(new[] { Calendar }, chosen.StoreNames.ToArray());
        Assert.AreEqual(0, snapshot.Stores.Count);
    }

    [TestMethod]
    public async Task ARefusalOfAStoreNoStoreKindNames_NamesItByItsOwnText()
    {
        await using var serving = await ComposeAsync();
        var stores = WithCalendar(serving.Stores, [], refuses: true);

        var refusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(() => stores.ResetAsync(Calendar, TestContext.CancellationToken));

        Assert.AreEqual(Calendar, refusal.Store);
        StringAssert.StartsWith(refusal.Message, "calendar: the store could not be reset. ");
    }

    [TestMethod]
    public async Task ARefusalOfABuiltInStore_NamesItByTheWordsItAlwaysHad()
    {
        await using var serving = await ComposeAsync();

        var refusal = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => serving.Stores.ResetAsync([StoreName.Keyspace], TestContext.CancellationToken));

        Assert.AreEqual(StoreName.Keyspace, refusal.Store);
        Assert.AreEqual("Keyspace: This instance does not hold this store.", refusal.Message);
    }

    [TestMethod]
    public async Task ResetAsync_ForAWellFormedStoreNameTheInstanceDoesNotHold_ThrowsArgumentOutOfRange()
    {
        await using var serving = await ComposeAsync();

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => serving.Stores.ResetAsync(Calendar, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => serving.Stores.TakeSnapshotAsync(Calendar, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => serving.Stores.ResetAsync(StoreKind.Keyspace, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task AChosenSetNamingAMissingStoreNoKindNames_IsRefusedAfterTheBuiltInOnesInOrder()
    {
        await using var serving = await ComposeAsync();
        var snapshot = await serving.Stores.TakeSnapshotAsync(TestContext.CancellationToken);

        var custom = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => serving.Stores.ResetAsync([new StoreName("zebra"), Calendar], TestContext.CancellationToken));
        var mixed = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => serving.Stores.RestoreAsync(snapshot, [Calendar, StoreName.Zones], TestContext.CancellationToken));

        Assert.AreEqual(Calendar, custom.Store);
        Assert.AreEqual(StoreName.Zones, mixed.Store);
    }

    [TestMethod]
    public async Task TheStoreKindOverloads_ForwardToTheStoreNameOnes()
    {
        await using var serving = await ComposeAsync();
        var stores = serving.Stores;

        await stores.ResetAsync(StoreKind.Mail, TestContext.CancellationToken);
        var single = await stores.TakeSnapshotAsync(StoreKind.Mail, TestContext.CancellationToken);
        await stores.ResetAsync([StoreKind.Bus, StoreKind.Mail], TestContext.CancellationToken);
        var chosen = await stores.TakeSnapshotAsync([StoreKind.Bus, StoreKind.Mail], TestContext.CancellationToken);
        await stores.RestoreAsync(chosen, [StoreKind.Mail], TestContext.CancellationToken);
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => stores.ResetAsync((IReadOnlyCollection<StoreName>)null!, TestContext.CancellationToken));

        CollectionAssert.AreEqual(new[] { StoreName.Mail }, single.StoreNames.ToArray());
        CollectionAssert.AreEqual(new[] { StoreName.Mail, StoreName.Bus }, chosen.StoreNames.ToArray());
    }

    private static ComposedStores WithCalendar(ComposedStores stores, List<string> calls, bool refuses = false) =>
        TestComposedStores.Create(
            stores.Content,
            stores.MetadataIndex,
            stores.Mail,
            stores.Bus,
            stores.Accounts,
            ComposedStores.DefaultMaxSnapshotBytes,
            [CalendarRegistration(calls, refuses)]);

    private static ComposedStoreRegistration CalendarRegistration(List<string> calls, bool refuses) =>
        new(
            Calendar,
            _ => Step(calls, "reset", refuses),
            (_, _) => Step(calls, "snapshot", refuses)
                .ContinueWith(_ => new TakenSnapshot(Calendar, 0, _ => Step(calls, "restore", refuses)), TaskScheduler.Default));

    private static Task Step(List<string> calls, string call, bool refuses)
    {
        if (refuses)
        {
            throw new InvalidOperationException("no calendar");
        }

        calls.Add(call);
        return Task.CompletedTask;
    }

    private async Task<ComposedServing> ComposeAsync()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--allow-anonymous", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System) },
            TestContext.CancellationToken);
        return start.Serving!;
    }
}
