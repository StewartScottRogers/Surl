using Surl.Cli;
using Surl.Control;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>routes</c> store (ADR-0201): held only when <c>http</c> or <c>https</c> is served, scripted through its generic
/// operations from <c>--seed</c> and the control target, reset, snapshotted and restored with the instance.
/// </summary>
[TestClass]
public sealed class ScriptedResponseStoreTests
{
    private static readonly StoreName Routes = new("routes");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnHttpInstance_ListsTheThreeRouteOperationsWithTheirKinds()
    {
        await using var running = await ComposeAsync("http://127.0.0.1:0/");

        var routes = running.Stores.DescribeStores().Single(store => store.Store == Routes);

        CollectionAssert.AreEqual(new[] { "add_route", "list_routes", "read_requests" }, routes.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.Read },
            routes.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { "method", "path", "status", "body", "content_type", "headers", "times", "keep_on_reset" },
            routes.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
    }

    [TestMethod]
    public async Task DescribeStores_AnInstanceServingNoHttp_HoldsNoRoutesStore()
    {
        await using var running = await ComposeAsync("pop3://127.0.0.1:0/");

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == Routes));
    }

    [TestMethod]
    public async Task RunOperationAsync_AddRouteThenList_WritesTheRouteAndPublishesSeeded()
    {
        await using var running = await ComposeAsync("http://127.0.0.1:0/");
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await AddAsync(running, ("method", "post"), ("path", "/orders/*"), ("status", 201L), ("times", 2L));
        var writer = new RecordingWriter();
        await running.Stores.RunOperationAsync(Routes, "list_routes", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "routes[", "id=r1", "method=POST", "path=/orders/*", "status=201", "remaining=2", "]" }, writer.Written);
        Assert.IsTrue(subscription.TryRead(out var published));
        var changed = (StoreChangedEvent)published!;
        Assert.AreEqual((Routes, "r1"), (changed.Store, changed.Name));
        Assert.AreEqual(StoreChange.Seeded, changed.Change);
    }

    [TestMethod]
    public async Task RunOperationAsync_ARouteTheBookRefuses_IsTheStoresRefusalAndAddsNothing()
    {
        await using var running = await ComposeAsync("http://127.0.0.1:0/");

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(running, ("method", "GET"), ("path", "nope")));

        StringAssert.StartsWith(refusal.Message, "The path must start with /");
        var writer = new RecordingWriter();
        await running.Stores.RunOperationAsync(Routes, "list_routes", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        CollectionAssert.AreEqual(new[] { "routes[", "]" }, writer.Written);
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheRoutesStore_DropKeepAndPutBackRoutes()
    {
        await using var running = await ComposeAsync("http://127.0.0.1:0/");
        await AddAsync(running, ("method", "GET"), ("path", "/kept"), ("keep_on_reset", true));
        await AddAsync(running, ("method", "GET"), ("path", "/dropped"));
        var snapshot = await running.Stores.TakeSnapshotAsync(Routes, TestContext.CancellationToken);

        await running.Stores.ResetAsync(Routes, TestContext.CancellationToken);
        var afterReset = await ListPathsAsync(running);
        await running.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var afterRestore = await ListPathsAsync(running);

        CollectionAssert.AreEqual(new[] { "path=/kept" }, afterReset);
        CollectionAssert.AreEqual(new[] { "path=/kept", "path=/dropped" }, afterRestore);
    }

    [TestMethod]
    public async Task ControlTarget_RunsTheRouteOperationsAndMapsARefusalToConflict()
    {
        await using var running = await ComposeAsync("http://127.0.0.1:0/");
        var target = new ComposedControlTarget(running.Events, running.Faults, running.Stores);
        var arguments = new Dictionary<string, StoreArgumentValue>
        {
            ["method"] = StoreArgumentValue.Text("PUT"),
            ["path"] = StoreArgumentValue.Text("/x"),
            ["status"] = StoreArgumentValue.Integer(202),
        };

        await target.RunStoreOperationAsync(Routes, "add_route", arguments, new RecordingWriter(), TestContext.CancellationToken);
        arguments["status"] = StoreArgumentValue.Integer(7);
        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(Routes, "add_route", arguments, new RecordingWriter(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        CollectionAssert.AreEqual(new[] { "path=/x" }, await ListPathsAsync(running));
    }

    [TestMethod]
    public async Task ComposeAsync_SeedOption_ScriptsARouteBeforeAnyListenerBinds()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "--seed", "routes:add_route;method=POST;path=/hook;status=202;body=ok", "http://127.0.0.1:0/"], []).CommandLine!,
            new StartTestSeams().Seams,
            TestContext.CancellationToken);
        await using var running = start.Serving!;

        CollectionAssert.AreEqual(new[] { "path=/hook" }, await ListPathsAsync(running));
    }

    private Task AddAsync(ComposedServing running, params (string Name, object Value)[] given) =>
        running.Stores.RunOperationAsync(
            Routes,
            "add_route",
            given.ToDictionary(
                pair => pair.Name,
                pair => pair.Value switch
                {
                    string text => StoreArgumentValue.Text(text),
                    long number => StoreArgumentValue.Integer(number),
                    _ => StoreArgumentValue.Flag((bool)pair.Value),
                },
                StringComparer.Ordinal),
            new RecordingWriter(),
            TestContext.CancellationToken);

    private async Task<string[]> ListPathsAsync(ComposedServing running)
    {
        var writer = new RecordingWriter();
        await running.Stores.RunOperationAsync(Routes, "list_routes", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        return [.. writer.Written.Where(line => line.StartsWith("path=", StringComparison.Ordinal))];
    }

    private async Task<ComposedServing> ComposeAsync(string listenUrl)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", listenUrl], []).CommandLine!,
            new StartTestSeams().Seams,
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
}
