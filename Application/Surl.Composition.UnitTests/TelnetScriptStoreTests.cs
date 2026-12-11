using Surl.Cli;
using Surl.Control;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Telnet;

namespace Surl.Composition;

/// <summary>
/// The <c>telnet</c> store (ADR-0205): held only when <c>telnet</c> is served, seeded through its generic operations from
/// <c>--seed</c> and the control target, read back, reset, snapshotted and restored with the instance.
/// </summary>
[TestClass]
public sealed class TelnetScriptStoreTests
{
    private static readonly StoreName Telnet = new("telnet");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceServingNoTelnet_HoldsNoTelnetStore()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["pop3://127.0.0.1:0/"], ["pop3"]).CommandLine!,
            new StartTestSeams().Seams,
            TestContext.CancellationToken);
        await using var running = start.Serving!;

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == Telnet));
    }

    [TestMethod]
    public async Task ControlTarget_SeedsAReplyAndMapsARefusalToConflict()
    {
        await using var running = await ComposeAsync([]);
        var target = new ComposedControlTarget(running.Events, running.Faults, running.Stores);
        var arguments = new Dictionary<string, StoreArgumentValue>
        {
            ["line"] = StoreArgumentValue.Text("a"),
            ["reply"] = StoreArgumentValue.Text("b"),
        };

        await target.RunStoreOperationAsync(Telnet, "add_reply", arguments, new RecordingWriter(), TestContext.CancellationToken);
        arguments["match"] = StoreArgumentValue.Text("regex");
        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(Telnet, "add_reply", arguments, new RecordingWriter(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        Assert.HasCount(6, await ListAsync(running, "list_script"));
    }

    [TestMethod]
    public async Task ComposeAsync_SeedOption_ScriptsTheConversationBeforeAnyListenerBinds()
    {
        await using var running = await ComposeAsync(["--seed", "telnet:add_reply;line=hi;reply=hello"]);

        Assert.Contains("reply=hello", await ListAsync(running, "list_script"));
    }

    private Task<string[]> ListAsync(ComposedServing running, string operation) => ReadAsync(running, operation);

    private async Task<string[]> ReadAsync(ComposedServing running, string operation)
    {
        var writer = new RecordingWriter();
        await running.Stores.RunOperationAsync(Telnet, operation, new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        return [.. writer.Written];
    }

    private async Task<ComposedServing> ComposeAsync(string[] options)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse([.. options, "telnet://127.0.0.1:0/"], ["telnet"]).CommandLine!,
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
