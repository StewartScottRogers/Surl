using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Describing and running a held store's operations by name (ADR-0200 decision 5, BL-2478), over test-only stores
/// passed to <see cref="ComposedStores"/> as additional registrations. No network.
/// </summary>
[TestClass]
public sealed class ComposedStoresOperationsTests
{
    private static readonly StoreName Calendar = new("calendar");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AStoreWithOperations_ListsThemWithKindsAndArgumentsAndLeavesOutAStoreWithNone()
    {
        await using var serving = await ComposeAsync();
        var stores = StoresWith(serving, new OperationsStore(Calendar, serving.Events), new OperationsStore(new StoreName("silent"), serving.Events, hasOperations: false));

        var described = stores.DescribeStores().Where(description => description.Store == Calendar || description.Store.Text == "silent").ToList();

        Assert.HasCount(1, described);
        Assert.AreEqual(Calendar, described[0].Store);
        CollectionAssert.AreEqual(new[] { "seed_event", "read_title", "list_titles" }, described[0].Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Read, StoreOperationKind.List },
            described[0].Operations.Select(operation => operation.Kind).ToArray());
        Assert.AreEqual("title", described[0].Operations[0].Arguments[0].Name);
    }

    [TestMethod]
    public async Task RunOperationAsync_ASeed_ChangesTheStorePublishesSeededAndIgnoresTheFaultPlan()
    {
        await using var serving = await ComposeAsync();
        serving.Faults.Add(new FaultRule(string.Empty, FaultKind.RefuseLogin));
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var calendar = new OperationsStore(Calendar, serving.Events);
        var stores = StoresWith(serving, calendar);

        await stores.RunOperationAsync(
            Calendar,
            "seed_event",
            new Dictionary<string, StoreArgumentValue> { ["title"] = StoreArgumentValue.Text("lunch") },
            new CountingWriter(),
            TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "lunch" }, calendar.Titles.ToArray());
        Assert.IsTrue(subscription.TryRead(out var published));
        Assert.AreEqual(StoreChange.Seeded, ((StoreChangedEvent)published!).Change);
        Assert.IsFalse(subscription.TryRead(out _));
    }

    [TestMethod]
    public async Task RunOperationAsync_AReadAndAList_WriteTheirResultToTheWriter()
    {
        await using var serving = await ComposeAsync();
        var calendar = new OperationsStore(Calendar, serving.Events);
        calendar.Titles.Add("lunch");
        var stores = StoresWith(serving, calendar);
        var writer = new CountingWriter();

        await stores.RunOperationAsync(Calendar, "read_title", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        await stores.RunOperationAsync(Calendar, "list_titles", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);

        Assert.AreEqual(2, writer.Writes);
    }

    [TestMethod]
    public async Task RunOperationAsync_AStoresOwnRefusal_ReachesTheCallerAsTheTypedException()
    {
        await using var serving = await ComposeAsync();
        var stores = StoresWith(serving, new OperationsStore(Calendar, serving.Events));

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => stores.RunOperationAsync(Calendar, "list_titles", Titled("full"), new CountingWriter(), TestContext.CancellationToken));

        Assert.AreEqual("the calendar is full", refusal.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_AnUnknownStoreOrOperation_IsRefusedAsNotFoundAndNothingChanges()
    {
        await using var serving = await ComposeAsync();
        var calendar = new OperationsStore(Calendar, serving.Events);
        var stores = StoresWith(serving, calendar);

        var noStore = await Assert.ThrowsExactlyAsync<StoreNotFoundException>(
            () => stores.RunOperationAsync(new StoreName("other"), "seed_event", Titled("x"), new CountingWriter(), TestContext.CancellationToken));
        var noOperation = await Assert.ThrowsExactlyAsync<StoreNotFoundException>(
            () => stores.RunOperationAsync(Calendar, "nope", Titled("x"), new CountingWriter(), TestContext.CancellationToken));

        Assert.AreEqual("no store named 'other' is held by this instance", noStore.Message);
        Assert.AreEqual("the store 'calendar' has no operation 'nope'", noOperation.Message);
        Assert.IsEmpty(calendar.Titles);
    }

    [TestMethod]
    public async Task RunOperationAsync_ABadArgument_IsRefusedAndNothingChanges()
    {
        await using var serving = await ComposeAsync();
        var calendar = new OperationsStore(Calendar, serving.Events);
        var stores = StoresWith(serving, calendar);

        var missing = await Assert.ThrowsExactlyAsync<StoreArgumentException>(
            () => stores.RunOperationAsync(Calendar, "seed_event", new Dictionary<string, StoreArgumentValue>(), new CountingWriter(), TestContext.CancellationToken));
        var wrongType = await Assert.ThrowsExactlyAsync<StoreArgumentException>(
            () => stores.RunOperationAsync(
                Calendar, "seed_event", new Dictionary<string, StoreArgumentValue> { ["title"] = StoreArgumentValue.Integer(1) }, new CountingWriter(), TestContext.CancellationToken));

        Assert.AreEqual("missing required argument 'title'", missing.Message);
        Assert.AreEqual("argument 'title' must be text", wrongType.Message);
        Assert.IsEmpty(calendar.Titles);
    }

    [TestMethod]
    public async Task RunOperationAsync_ANullArgument_IsRefused()
    {
        await using var serving = await ComposeAsync();
        var stores = StoresWith(serving, new OperationsStore(Calendar, serving.Events));
        var none = new Dictionary<string, StoreArgumentValue>();

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => stores.RunOperationAsync(Calendar, null!, none, new CountingWriter(), TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => stores.RunOperationAsync(Calendar, "seed_event", null!, new CountingWriter(), TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => stores.RunOperationAsync(Calendar, "seed_event", none, null!, TestContext.CancellationToken));
    }

    private static Dictionary<string, StoreArgumentValue> Titled(string title) =>
        new() { ["title"] = StoreArgumentValue.Text(title) };

    private static ComposedStores StoresWith(ComposedServing serving, params ISurlStore[] additional) =>
        TestComposedStores.Create(
            serving.Stores.Content,
            serving.Stores.MetadataIndex,
            serving.Stores.Mail,
            serving.Stores.Bus,
            serving.Stores.Accounts,
            additionalRegistrations: additional);

    private async Task<ComposedServing> ComposeAsync()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "http://127.0.0.1:8080"], []).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);

        return start.Serving!;
    }

    private sealed class CountingWriter : IStoreResultWriter
    {
        public int Writes { get; private set; }

        public void Text(string name, string? value) => Writes++;

        public void Number(string name, long value) => Writes++;

        public void Flag(string name, bool value) => Writes++;

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Writes++;

        public void BeginList(string name) => Writes++;

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList()
        {
        }
    }

    private sealed class OperationsStore(StoreName name, ISurlEventPublisher events, bool hasOperations = true) : ISurlStore
    {
        public List<string> Titles { get; } = [];

        public StoreName Name => name;

        public IReadOnlyList<StoreName> Dependencies => [];

        public IReadOnlyList<StoreName> LoadsAfter => [];

        public IReadOnlyList<StoreAgreement> Agreements => [];

        public string? FolderName => null;

        public IReadOnlyList<StoreOperation> Operations => hasOperations ? [SeedEvent(), ReadTitle(), ListTitles()] : [];

        public Task ResetAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;

        private StoreOperation SeedEvent() => new(
            "seed_event",
            StoreOperationKind.Seed,
            "Adds an event.",
            [new StoreArgument("title", StoreArgumentType.Text, true, "The event's title.")],
            (values, writer, cancellationToken) =>
            {
                Titles.Add(values.Text("title")!);
                events.Publish(new StoreChangedEvent(StoreKind.Keyspace, StoreChange.Seeded, values.Text("title")!, null, null));
                return Task.CompletedTask;
            });

        private StoreOperation ReadTitle() => new(
            "read_title",
            StoreOperationKind.Read,
            "Reads the first title.",
            [],
            (values, writer, cancellationToken) =>
            {
                writer.Text("title", Titles[0]);
                return Task.CompletedTask;
            });

        private StoreOperation ListTitles() => new(
            "list_titles",
            StoreOperationKind.List,
            "Lists the titles.",
            [new StoreArgument("title", StoreArgumentType.Text, false, "A title that makes the store refuse.")],
            (values, writer, cancellationToken) =>
            {
                if (values.Text("title") == "full")
                {
                    throw new StoreOperationRefusedException("the calendar is full");
                }

                writer.BeginList("titles");
                writer.EndList();
                return Task.CompletedTask;
            });
    }
}
