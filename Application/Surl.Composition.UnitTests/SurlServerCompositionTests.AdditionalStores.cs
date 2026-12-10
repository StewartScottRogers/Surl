using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A host's own stores, handed through <c>SurlServerCompositionSeams.AdditionalStores</c>, join the registry after the
/// built-ins and are reachable, controlled and refused as ADR-0200 decision 4 says (BL-2475).
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private static AdditionalStore Calendar(CalendarTestStore store) => new(store.Name, _ => store);

    private async Task<SurlServerStart> StartWithAdditionalStoresAsync(
        StartTestSeams seams, IReadOnlyList<AdditionalProtocolServer> servers, params AdditionalStore[] stores) =>
        await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("http://127.0.0.1:0"),
            seams.Seams with { AdditionalStores = stores, AdditionalProtocolServers = servers },
            TestContext.CancellationToken);

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStore_IsReachedByAnAdditionalServerThroughGetStore()
    {
        var calendar = new CalendarTestStore("calendar");
        CalendarTestStore? found = null;
        var server = new AdditionalProtocolServer(
            new ProtocolServerRegistration(["x-test"], services =>
            {
                found = services.GetStore<CalendarTestStore>();
                return new SchemeOnlyServer("x-test");
            }),
            []);

        var start = await StartWithAdditionalStoresAsync(new StartTestSeams(), [server], Calendar(calendar));

        await using var serving = start.Serving!;
        Assert.AreSame(calendar, found);
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStore_IsResetSnapshottedAndRestoredAfterTheBuiltIns()
    {
        var calendar = new CalendarTestStore("calendar");
        var start = await StartWithAdditionalStoresAsync(new StartTestSeams(), [], Calendar(calendar));
        await using var serving = start.Serving!;
        var token = TestContext.CancellationToken;
        calendar.Entries.Add("lunch");

        var snapshot = await serving.Stores.TakeSnapshotAsync(token);
        await serving.Stores.ResetAsync(token);
        var isEmptyAfterReset = calendar.Entries.Count == 0;
        await serving.Stores.RestoreAsync(snapshot, token);

        Assert.AreEqual(new StoreName("calendar"), serving.Stores.RegisteredStoreOrder[^1]);
        Assert.IsTrue(isEmptyAfterReset);
        CollectionAssert.AreEqual(new[] { "lunch" }, calendar.Entries);
    }

    [TestMethod]
    public async Task ComposeAsync_AdditionalStoresWithADependency_AreOrderedAfterWhatTheyDependOn()
    {
        var first = new CalendarTestStore("first", "second");
        var second = new CalendarTestStore("second");

        var start = await StartWithAdditionalStoresAsync(new StartTestSeams(), [], Calendar(first), Calendar(second));

        await using var serving = start.Serving!;
        CollectionAssert.AreEqual(
            new[] { new StoreName("second"), new StoreName("first") },
            serving.Stores.RegisteredStoreOrder.TakeLast(2).ToArray());
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreDependingOnAnOptionalBuiltInThisInstanceDoesNotHold_StartsAndFollowsTheRest()
    {
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], Calendar(new CalendarTestStore("calendar", "exchanges", "keyspace", "uploads")));

        await using var serving = start.Serving!;
        Assert.AreEqual(new StoreName("calendar"), serving.Stores.RegisteredStoreOrder[^1]);
        CollectionAssert.DoesNotContain(serving.Stores.RegisteredStoreOrder.ToArray(), StoreName.Exchanges);
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreNamedLikeABuiltIn_IsRefusedAndNothingIsBound()
    {
        var start = await StartWithAdditionalStoresAsync(new StartTestSeams(), [], Calendar(new CalendarTestStore("mail")));

        AssertRefused(start, "(2) The store name 'mail' is a built-in store's.");
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreNamedTwice_IsRefused()
    {
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], Calendar(new CalendarTestStore("calendar")), Calendar(new CalendarTestStore("calendar")));

        AssertRefused(start, "(2) The store 'calendar' is registered twice.");
    }

    [TestMethod]
    [DataRow("accounts")]
    [DataRow("content")]
    [DataRow("mail")]
    [DataRow("bus")]
    public async Task ComposeAsync_AnAdditionalStoreDependingOnAnAlwaysHeldBuiltIn_StartsAfterIt(string builtIn)
    {
        var calendar = new CalendarTestStore("calendar", builtIn);
        var start = await StartWithAdditionalStoresAsync(new StartTestSeams(), [], Calendar(calendar));

        await using var serving = start.Serving!;
        var order = serving.Stores.RegisteredStoreOrder;
        Assert.IsTrue(order.ToList().IndexOf(new StoreName(builtIn)) < order.ToList().IndexOf(new StoreName("calendar")));
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreDependingOnAnUnregisteredName_IsRefused()
    {
        var start = await StartWithAdditionalStoresAsync(new StartTestSeams(), [], Calendar(new CalendarTestStore("calendar", "nope")));

        AssertRefused(start, "(2) The store 'calendar' depends on 'nope', which no store registers.");
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreCreatedWithAnotherName_IsRefused()
    {
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], new AdditionalStore(new StoreName("calendar"), _ => new CalendarTestStore("notes")));

        AssertRefused(start, "(2) The store 'calendar' was created with the name 'notes'.");
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreOverADataDirectory_IsLoadedFromItsFolder()
    {
        var seams = new StartTestSeams();
        var disk = (InMemoryContentFileSystem)seams.Seams.DataDirectoryFileSystem!;
        var folder = Path.Join(Path.GetFullPath("served"), ".surl", "calendar");
        disk.CreateDirectory(folder);
        using (var file = disk.CreateFileForAsyncWrite(Path.Join(folder, "entries")))
        {
            file.Write(Encoding.UTF8.GetBytes("lunch\ndinner\n"));
        }

        var calendar = new CalendarTestStore("calendar");
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "http://127.0.0.1:0"),
            seams.Seams with { DataDirectoryFileSystem = disk, AdditionalStores = [Calendar(calendar)] },
            TestContext.CancellationToken);

        await using var serving = start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
        CollectionAssert.AreEqual(new[] { "lunch", "dinner" }, calendar.Entries);
    }

    private static void AssertRefused(SurlServerStart start, string line)
    {
        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { line }, start.Failure.Lines.ToArray());
    }
}
