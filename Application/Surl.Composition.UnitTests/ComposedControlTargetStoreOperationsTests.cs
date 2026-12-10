using Surl.Cli;
using Surl.Control;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <see cref="ComposedControlTarget"/> running a test-only store's operations and mapping the refusals of
/// <see cref="ComposedStores"/> to the refusal kinds ADR-0200 decision 5 names (BL-2485). No network.
/// </summary>
[TestClass]
public sealed class ComposedControlTargetStoreOperationsTests
{
    private static readonly StoreName Calendar = new("calendar");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStoresAndRunStoreOperation_ATestOnlyStore_AreDescribedAndRunThroughTheTarget()
    {
        await using var serving = await ComposeAsync();
        var store = new CalendarStore();
        var target = TargetOver(serving, store);
        var writer = new RecordingWriter();

        var described = target.DescribeStores();
        await target.RunStoreOperationAsync(Calendar, "add_event", Titled("lunch"), writer, TestContext.CancellationToken);

        var calendarDescription = described.Single(description => description.Store == Calendar);
        Assert.AreEqual("add_event", calendarDescription.Operations.Single().Name);
        CollectionAssert.AreEqual(new[] { "lunch" }, store.Titles.ToArray());
        CollectionAssert.AreEqual(new[] { "count=1" }, writer.Written);
    }

    [TestMethod]
    public async Task RunStoreOperation_APutFileOfAPathTheStoreRejects_IsRefusedConflict()
    {
        await using var serving = await ComposeAsync();
        var target = new ComposedControlTarget(serving.Events, serving.Faults, serving.Stores);
        var arguments = new Dictionary<string, StoreArgumentValue>
        {
            ["request_path"] = StoreArgumentValue.Text("/../x.txt"),
            ["contents"] = StoreArgumentValue.Bytes("a"u8.ToArray()),
        };

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(StoreName.Content, "put_file", arguments, new RecordingWriter(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        StringAssert.EndsWith(refusal.Message, "(DotSegment).");
    }

    [TestMethod]
    public async Task RunStoreOperation_AMalformedZone_IsRefusedConflictAsEveryStoresOwnRefusalIs()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "dns://127.0.0.1:5300"], ["dns"]).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        var target = new ComposedControlTarget(serving.Events, serving.Faults, serving.Stores);
        var arguments = new Dictionary<string, StoreArgumentValue>
        {
            ["apex"] = StoreArgumentValue.Text("bad.test"),
            ["zone_file_text"] = StoreArgumentValue.Text("this is not a zone file"),
        };

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(StoreName.Zones, "add_zone", arguments, new RecordingWriter(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        Assert.IsEmpty(serving.Stores.ListZoneApexes());
    }

    [TestMethod]
    [DataRow("other", "add_event", ControlRefusalKind.NotFound)]
    [DataRow("calendar", "nope", ControlRefusalKind.NotFound)]
    public async Task RunStoreOperation_AnUnknownStoreOrOperation_IsRefusedNotFoundAndNothingChanges(string store, string operation, ControlRefusalKind kind)
    {
        await using var serving = await ComposeAsync();
        var calendar = new CalendarStore();
        var target = TargetOver(serving, calendar);

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(new StoreName(store), operation, Titled("x"), new RecordingWriter(), TestContext.CancellationToken));

        Assert.AreEqual(kind, refusal.Kind);
        Assert.IsEmpty(calendar.Titles);
    }

    [TestMethod]
    public async Task RunStoreOperation_ABadArgument_IsRefusedBadRequestAndNothingChanges()
    {
        await using var serving = await ComposeAsync();
        var calendar = new CalendarStore();
        var target = TargetOver(serving, calendar);

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(Calendar, "add_event", new Dictionary<string, StoreArgumentValue>(), new RecordingWriter(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.BadRequest, refusal.Kind);
        Assert.AreEqual("missing required argument 'title'", refusal.Message);
        Assert.IsEmpty(calendar.Titles);
    }

    [TestMethod]
    public async Task RunStoreOperation_AStoresOwnRefusal_IsRefusedConflict()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOver(serving, new CalendarStore());

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(Calendar, "add_event", Titled("full"), new RecordingWriter(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        Assert.AreEqual("the calendar is full", refusal.Message);
    }

    private static Dictionary<string, StoreArgumentValue> Titled(string title) =>
        new() { ["title"] = StoreArgumentValue.Text(title) };

    private static ComposedControlTarget TargetOver(ComposedServing serving, ISurlStore additional) =>
        new(
            serving.Events,
            serving.Faults,
            TestComposedStores.Create(
                serving.Stores.Content,
                serving.Stores.MetadataIndex,
                serving.Stores.Mail,
                serving.Stores.Bus,
                serving.Stores.Accounts,
                additionalRegistrations: [additional]));

    private async Task<ComposedServing> ComposeAsync()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "http://127.0.0.1:8080"], []).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);

        return start.Serving!;
    }

    private sealed class RecordingWriter : IStoreResultWriter
    {
        public List<string> Written { get; } = [];

        public void Text(string name, string? value) => Written.Add($"{name}={value}");

        public void Number(string name, long value) => Written.Add($"{name}={value}");

        public void Flag(string name, bool value) => Written.Add($"{name}={value}");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Written.Add($"{name}={value.Length}");

        public void BeginList(string name) => Written.Add($"{name}[");

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList() => Written.Add("]");
    }

    private sealed class CalendarStore : ISurlStore
    {
        public List<string> Titles { get; } = [];

        public StoreName Name => Calendar;

        public IReadOnlyList<StoreName> Dependencies => [];

        public IReadOnlyList<StoreName> LoadsAfter => [];

        public IReadOnlyList<StoreAgreement> Agreements => [];

        public string? FolderName => null;

        public IReadOnlyList<StoreOperation> Operations =>
        [
            new StoreOperation(
                "add_event",
                StoreOperationKind.Seed,
                "Adds an event.",
                [new StoreArgument("title", StoreArgumentType.Text, true, "The event's title.")],
                (values, writer, cancellationToken) =>
                {
                    if (values.Text("title") == "full")
                    {
                        throw new StoreOperationRefusedException("the calendar is full");
                    }

                    Titles.Add(values.Text("title")!);
                    writer.Number("count", Titles.Count);
                    return Task.CompletedTask;
                }),
        ];

        public Task ResetAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
