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
    public async Task DescribeStores_ATelnetInstance_ListsTheFiveOperationsWithTheirKinds()
    {
        await using var running = await ComposeAsync([]);

        var telnet = running.Stores.DescribeStores().Single(store => store.Store == Telnet);

        CollectionAssert.AreEqual(
            new[] { "set_banner", "set_prompt", "add_reply", "list_script", "read_lines" },
            telnet.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.Read },
            telnet.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { "line", "reply", "match" },
            telnet.Operations[2].Arguments.Select(argument => argument.Name).ToArray());
    }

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
    public async Task RunOperationAsync_SeedingTheScript_ListsItAndPublishesSeeded()
    {
        await using var running = await ComposeAsync([]);
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(running, "set_banner", ("text", "Welcome"));
        await RunAsync(running, "set_prompt", ("text", "> "));
        await RunAsync(running, "add_reply", ("line", "show"), ("reply", "ok"), ("match", "prefix"));

        CollectionAssert.AreEqual(
            new[] { "rules[", "id=r1", "line=show", "match=prefix", "reply=ok", "]" },
            await ListAsync(running, "list_script"));
        Assert.IsTrue(subscription.TryRead(out var first));
        Assert.IsTrue(subscription.TryRead(out var second));
        Assert.IsTrue(subscription.TryRead(out var third));
        CollectionAssert.AreEqual(
            new[] { "banner", "prompt", "r1" },
            new[] { first, second, third }.Select(change => ((StoreChangedEvent)change!).Name).ToArray());
    }

    [TestMethod]
    [DataRow("add_reply", "match", "regex", "The match must be exact or prefix.")]
    [DataRow("add_reply", "line", "", "The line must be one line of text, not empty.")]
    public async Task RunOperationAsync_AnArgumentTheScriptRefuses_IsTheStoresRefusalAndAddsNothing(string operation, string argument, string value, string reason)
    {
        await using var running = await ComposeAsync([]);
        var given = new Dictionary<string, object> { ["line"] = "a", ["reply"] = "b" };
        given[argument] = value;

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(running, operation, [.. given.Select(pair => (pair.Key, pair.Value))]));

        StringAssert.StartsWith(refusal.Message, reason);
        CollectionAssert.AreEqual(new[] { "rules[", "]" }, await ListAsync(running, "list_script"));
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheTelnetStore_ForgetAndPutBackTheScript()
    {
        await using var running = await ComposeAsync([]);
        await RunAsync(running, "add_reply", ("line", "a"), ("reply", "b"));
        var snapshot = await running.Stores.TakeSnapshotAsync(Telnet, TestContext.CancellationToken);
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await running.Stores.ResetAsync(Telnet, TestContext.CancellationToken);
        var afterReset = await ListAsync(running, "list_script");
        await running.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var afterRestore = await ListAsync(running, "list_script");

        CollectionAssert.AreEqual(new[] { "rules[", "]" }, afterReset);
        Assert.HasCount(6, afterRestore);
        Assert.IsTrue(subscription.TryRead(out var reset));
        Assert.IsTrue(subscription.TryRead(out var restored));
        Assert.AreEqual(StoreChange.Reset, ((StoreChangedEvent)reset!).Change);
        Assert.AreEqual(StoreChange.Restored, ((StoreChangedEvent)restored!).Change);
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

    [TestMethod]
    public async Task ReadLines_AfterANoteOfALine_ListsWhatWasSentAndWhichRuleAnswered()
    {
        var script = new TelnetScript();
        script.AddReply("a", "b", null);
        script.Answer("a"u8);
        script.Answer("z"u8);
        var writer = new RecordingWriter();
        var operation = TelnetScriptStoreRegistration.Operations(script).Single(candidate => candidate.Name == "read_lines");

        await operation.RunAsync(StoreArgumentValues.Check(operation, new Dictionary<string, StoreArgumentValue>()), writer, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "lines[", "text=a", "rule=r1", "text=z", "rule=", "]" }, writer.Written.ToArray());
    }

    private Task RunAsync(ComposedServing running, string operation, params (string Name, object Value)[] given) =>
        running.Stores.RunOperationAsync(
            Telnet,
            operation,
            given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text((string)pair.Value), StringComparer.Ordinal),
            new RecordingWriter(),
            TestContext.CancellationToken);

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
