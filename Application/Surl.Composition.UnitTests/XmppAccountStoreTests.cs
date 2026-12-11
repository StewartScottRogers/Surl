using Surl.Cli;
using Surl.Control;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>xmpp</c> store (ADR-0204): held only when <c>xmpp</c> or <c>xmpps</c> is served, seeded through its generic
/// operations from <c>--seed</c> and the control target, read back, reset, snapshotted and restored with the instance.
/// </summary>
[TestClass]
public sealed class XmppAccountStoreTests
{
    private static readonly StoreName Xmpp = new("xmpp");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceServingNoXmpp_HoldsNoXmppStore()
    {
        await using var running = await ComposeAsync("pop3://127.0.0.1:0/");

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == Xmpp));
    }

    [TestMethod]
    public async Task ControlTarget_SeedsAnOfflineMessageAndMapsARefusalToConflict()
    {
        await using var running = await ComposeAsync("xmpp://127.0.0.1:0/");
        var target = new ComposedControlTarget(running.Events, running.Faults, running.Stores);
        var arguments = new Dictionary<string, StoreArgumentValue>
        {
            ["account"] = StoreArgumentValue.Text("juliet@127.0.0.1"),
            ["from"] = StoreArgumentValue.Text("romeo@127.0.0.1"),
            ["body"] = StoreArgumentValue.Text("Hi"),
        };

        await target.RunStoreOperationAsync(Xmpp, "add_offline_message", arguments, new RecordingWriter(), TestContext.CancellationToken);
        arguments["type"] = StoreArgumentValue.Text("headline");
        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(Xmpp, "add_offline_message", arguments, new RecordingWriter(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        Assert.HasCount(8, await ListAsync(running, "list_offline_messages"));
    }

    [TestMethod]
    public async Task ComposeAsync_SeedOption_SeedsARosterItemBeforeAnyListenerBinds()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "--seed", "xmpp:add_roster_item;account=juliet@127.0.0.1;contact=romeo@127.0.0.1;name=Romeo", "xmpp://127.0.0.1:0/"], ["xmpp"]).CommandLine!,
            new StartTestSeams().Seams with { AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        await using var running = start.Serving!;

        Assert.Contains("name=Romeo", await ListAsync(running, "list_roster_items"));
    }

    private async Task<string[]> ListAsync(ComposedServing running, string operation)
    {
        var writer = new RecordingWriter();
        await running.Stores.RunOperationAsync(Xmpp, operation, new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        return [.. writer.Written];
    }

    private async Task<ComposedServing> ComposeAsync(string listenUrl)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", listenUrl], ["xmpp"]).CommandLine!,
            new StartTestSeams().Seams with { AreExtensionsTurnedOn = true },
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
