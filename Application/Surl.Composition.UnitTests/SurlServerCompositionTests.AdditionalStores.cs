using System.Text;
using Surl.Content;
using Surl.Extended.Protocol.Amqp0;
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
    public async Task ComposeAsync_AnAdditionalStoreInABuiltInStoresFolder_IsRefusedAndNothingIsBound()
    {
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], Calendar(new CalendarTestStore("calendar") { FolderName = "objects" }));

        AssertRefused(start, "(2) The store 'calendar' has the folder name 'objects', which a built-in store uses.");
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreWhoseFolderLeavesSurl_IsRefusedAndNothingIsBound()
    {
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], Calendar(new CalendarTestStore("calendar") { FolderName = ".." }));

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        Assert.IsTrue(start.Failure.IsStoreRegistrationRefusal);
        StringAssert.StartsWith(start.Failure.Lines[0], "(2) The store 'calendar' has the folder name '..', which is not snake_case ASCII");
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreNamedServedContent_IsRefusedAsABuiltInStores()
    {
        var start = await StartWithAdditionalStoresAsync(new StartTestSeams(), [], Calendar(new CalendarTestStore("served_content")));

        AssertRefused(start, "(2) The store name 'served_content' is a built-in store's.");
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreDependingOnServedContent_IsRefusedAndLeaksNothing()
    {
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], Calendar(new CalendarTestStore("calendar", "served_content")));

        AssertRefused(start, "(2) The store 'calendar' depends on 'served_content', which no store registers.");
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
    public async Task ComposeAsync_AdditionalStoresDependingOnEachOther_AreRefusedAsARegistration()
    {
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], Calendar(new CalendarTestStore("a", "b")), Calendar(new CalendarTestStore("b", "a")));

        AssertRefused(start, "(2) The stores depend on each other in a cycle: a, b.");
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreThatCannotLoad_IsRefusedAsALoadNotARegistration()
    {
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], Calendar(new CalendarTestStore("calendar") { LoadFailure = new StoreLoadException("entries", "bad") }));

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        Assert.IsFalse(start.Failure.IsStoreRegistrationRefusal);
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

    private async Task<(string Log, SurlServingOutcome Outcome)> ServeAndStopAsync(ComposedServing serving)
    {
        var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(log), stop.Token);
        await stop.CancelAsync();
        var outcome = await serve;
        return (log.ToString(), outcome);
    }

    private Task<SurlServerStart> StartOverDirectoryAsync(SurlServerCompositionSeams seams, params AdditionalStore[] stores) =>
        SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "http://127.0.0.1:0"),
            seams with { AdditionalStores = stores },
            TestContext.CancellationToken);

    [TestMethod]
    public async Task ServeAsync_AnAdditionalStoreOverADataDirectory_IsSavedAtStopAndLoadedBackByASecondStart()
    {
        var seams = new StartTestSeams().Seams;
        var first = new CalendarTestStore("calendar") { Entries = ["lunch", "dinner"] };
        var startedFirst = await StartOverDirectoryAsync(seams, Calendar(first));
        await using (var serving = startedFirst.Serving!)
        {
            Assert.AreEqual(SurlExitCode.Ok, (await ServeAndStopAsync(serving)).Outcome.ExitCode);
        }

        var second = new CalendarTestStore("calendar");
        var startedSecond = await StartOverDirectoryAsync(seams, Calendar(second));
        await using var _ = startedSecond.Serving!;
        CollectionAssert.AreEqual(new[] { "lunch", "dinner" }, second.Entries);
    }

    [TestMethod]
    public async Task ServeAsync_AStoreWithAFolderName_IsSavedInThatFolder()
    {
        var seams = new StartTestSeams().Seams;
        var store = new CalendarTestStore("calendar") { FolderName = "diary", Entries = ["lunch"] };
        await using (var serving = (await StartOverDirectoryAsync(seams, Calendar(store))).Serving!)
        {
            await ServeAndStopAsync(serving);
        }

        var disk = (InMemoryContentFileSystem)seams.DataDirectoryFileSystem!;
        Assert.AreEqual(ContentEntryKind.File, disk.GetEntryKind(Path.Join(Path.GetFullPath("served"), ".surl", "diary", "entries")));
    }

    [TestMethod]
    public async Task ServeAsync_AStoreThatCannotBeSaved_ReportsExit23AndTheOthersAreStillSaved()
    {
        var seams = new StartTestSeams().Seams;
        var broken = new CalendarTestStore("broken") { SaveFailure = new IOException("disk full") };
        var kept = new CalendarTestStore("kept", "broken") { Entries = ["lunch"] };
        await using var serving = (await StartOverDirectoryAsync(seams, Calendar(broken), Calendar(kept))).Serving!;

        var (log, outcome) = await ServeAndStopAsync(serving);

        Assert.AreEqual(SurlExitCode.CouldNotWriteFile, outcome.ExitCode);
        var line = outcome.Failure!.Lines.Single();
        StringAssert.StartsWith(line, "(23) Could not write ");
        Assert.DoesNotContain("warning", log);
        StringAssert.EndsWith(line, ": disk full");
        var disk = (InMemoryContentFileSystem)seams.DataDirectoryFileSystem!;
        Assert.AreEqual(ContentEntryKind.File, disk.GetEntryKind(Path.Join(Path.GetFullPath("served"), ".surl", "kept", "entries")));
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task ComposeAsync_AnAdditionalStoreWhoseLoadThrowsAFileError_IsRefusedAsCouldNotRead(Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, "cannot open")!;
        var start = await StartWithAdditionalStoresAsync(
            new StartTestSeams(), [], Calendar(new CalendarTestStore("calendar") { LoadFailure = failure }));

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        var line = start.Failure.Lines.Single();
        StringAssert.StartsWith(line, "(37) Could not read ");
        StringAssert.EndsWith(line, ": cannot open");
        Assert.IsFalse(start.Failure.IsStoreRegistrationRefusal);
    }

    [TestMethod]
    public async Task ComposeAsync_AnAdditionalStoreDependingOnExchanges_LoadsAfterTheAmqp0Exchanges()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        var exchangeFile = Path.Join(Path.GetFullPath("served"), ".surl", Amqp0ExchangeFiles.StateFolderName, Amqp0ExchangeFiles.ExchangesFileName);
        disk.CreateDirectory(Path.GetDirectoryName(exchangeFile)!);
        using (var file = disk.CreateFileForAsyncWrite(exchangeFile))
        {
            file.Write("not an exchange file"u8);
        }

        var calendar = new CalendarTestStore("calendar", "exchanges");
        var seams = new StartTestSeams().Seams with
        {
            DataDirectoryFileSystem = disk,
            AreExtensionsTurnedOn = true,
            AdditionalStores = [Calendar(calendar)],
        };

        var start = await SurlServerComposition.ComposeAsync(ParseWithAmqp("--directory", "served", "amqp://127.0.0.1:0"), seams, TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        Assert.AreEqual(0, calendar.LoadCalls);
    }

    [TestMethod]
    public async Task ServeAsync_AStoreWhoseSaveThrowsAnythingButAFileError_ReportsExit23AndTheOthersAreStillSaved()
    {
        var seams = new StartTestSeams().Seams;
        var broken = new CalendarTestStore("broken") { SaveFailure = new InvalidOperationException("odd") };
        var kept = new CalendarTestStore("kept", "broken") { Entries = ["lunch"] };
        await using var serving = (await StartOverDirectoryAsync(seams, Calendar(broken), Calendar(kept))).Serving!;

        var (log, outcome) = await ServeAndStopAsync(serving);

        Assert.AreEqual(SurlExitCode.CouldNotWriteFile, outcome.ExitCode);
        var line = outcome.Failure!.Lines.Single();
        StringAssert.StartsWith(line, "(23) Could not write ");
        Assert.DoesNotContain("warning", log);
        StringAssert.EndsWith(line, ": odd");
        var disk = (InMemoryContentFileSystem)seams.DataDirectoryFileSystem!;
        Assert.AreEqual(ContentEntryKind.File, disk.GetEntryKind(Path.Join(Path.GetFullPath("served"), ".surl", "kept", "entries")));
    }

    [TestMethod]
    public async Task ServeAsync_ServingFailedAndAStoreCannotBeSaved_TheServingOutcomeStandsAndTheSaveFailureIsWarnedAbout()
    {
        var seams = new StartTestSeams(new FakeListenerFactory { AcceptFailure = new InvalidOperationException("accept broke") }).Seams;
        var broken = new CalendarTestStore("broken") { SaveFailure = new IOException("disk full") };
        await using var serving = (await StartOverDirectoryAsync(seams, Calendar(broken))).Serving!;

        var (log, outcome) = await ServeAndStopAsync(serving);

        Assert.AreEqual(SurlExitCode.InternalError, outcome.ExitCode);
        Assert.AreEqual("(125) Internal error: accept broke", outcome.Failure!.Lines.Single());
        StringAssert.Contains(log, "surl: warning: (23) Could not write ");
        StringAssert.Contains(log, "disk full");
    }

    [TestMethod]
    public async Task ServeAsync_ServingThrows_StillSavesTheStoresAndTheExceptionPropagates()
    {
        var baseSeams = new StartTestSeams().Seams;
        var seams = baseSeams with { CreateListenerFactory = _ => throw new InvalidOperationException("no listeners") };
        var store = new CalendarTestStore("calendar") { Entries = ["lunch"] };
        await using var serving = (await StartOverDirectoryAsync(seams, Calendar(store))).Serving!;

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => serving.ServeAsync(StartTestSeams.Outputs(new StringWriter()), TestContext.CancellationToken));

        var disk = (InMemoryContentFileSystem)baseSeams.DataDirectoryFileSystem!;
        Assert.AreEqual(ContentEntryKind.File, disk.GetEntryKind(Path.Join(Path.GetFullPath("served"), ".surl", "calendar", "entries")));
    }

    [TestMethod]
    public async Task ServeAsync_WithoutADataDirectory_SavesNothing()
    {
        var seams = new StartTestSeams();
        var start = await StartWithAdditionalStoresAsync(seams, [], Calendar(new CalendarTestStore("calendar") { Entries = ["lunch"] }));
        await using var serving = start.Serving!;

        Assert.AreEqual(SurlExitCode.Ok, (await ServeAndStopAsync(serving)).Outcome.ExitCode);
    }

    private static void AssertRefused(SurlServerStart start, string line)
    {
        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { line }, start.Failure.Lines.ToArray());
        Assert.IsTrue(start.Failure.IsStoreRegistrationRefusal);
    }
}
