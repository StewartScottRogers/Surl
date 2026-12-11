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
    public async Task DescribeStores_AnInstanceServingNoHttp_HoldsNoRoutesStore()
    {
        await using var running = await ComposeAsync("pop3://127.0.0.1:0/");

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == Routes));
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
