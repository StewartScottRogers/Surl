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
    public async Task DescribeStores_AnXmppInstance_ListsTheFourOperationsWithTheirKinds()
    {
        await using var running = await ComposeAsync("xmpp://127.0.0.1:0/");

        var xmpp = running.Stores.DescribeStores().Single(store => store.Store == Xmpp);

        CollectionAssert.AreEqual(
            new[] { "add_roster_item", "add_offline_message", "list_roster_items", "list_offline_messages" },
            xmpp.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.List },
            xmpp.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { "account", "contact", "name", "subscription", "groups" },
            xmpp.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
    }

    [TestMethod]
    public async Task DescribeStores_AnInstanceServingNoXmpp_HoldsNoXmppStore()
    {
        await using var running = await ComposeAsync("pop3://127.0.0.1:0/");

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == Xmpp));
    }

    [TestMethod]
    public async Task RunOperationAsync_SeedingARosterItemAndAnOfflineMessage_ListsThemAndPublishesSeeded()
    {
        await using var running = await ComposeAsync("xmpp://127.0.0.1:0/");
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(running, "add_roster_item", ("account", "juliet@127.0.0.1"), ("contact", "romeo@127.0.0.1"), ("name", "Romeo"), ("subscription", "both"), ("groups", "Friends\nFamily"));
        await RunAsync(running, "add_offline_message", ("account", "juliet@127.0.0.1"), ("from", "romeo@127.0.0.1/orchard"), ("body", "Hi"), ("stamp", "2026-12-01T09:30:00Z"));

        CollectionAssert.AreEqual(
            new[] { "roster_items[", "account=juliet@127.0.0.1", "contact=romeo@127.0.0.1", "name=Romeo", "subscription=both", "groups=Friends\nFamily", "]" },
            await ListAsync(running, "list_roster_items"));
        CollectionAssert.AreEqual(
            new[] { "offline_messages[", "id=offline-1", "account=juliet@127.0.0.1", "from=romeo@127.0.0.1/orchard", "type=chat", "body=Hi", "stamp=2026-12-01T09:30:00Z", "]" },
            await ListAsync(running, "list_offline_messages"));
        Assert.IsTrue(subscription.TryRead(out var first));
        Assert.IsTrue(subscription.TryRead(out var second));
        var changes = new[] { (StoreChangedEvent)first!, (StoreChangedEvent)second! };
        Assert.IsTrue(changes.All(change => change.Store == Xmpp && change.Change == StoreChange.Seeded));
        Assert.AreEqual("juliet@127.0.0.1 roster romeo@127.0.0.1", changes[0].Name);
        Assert.AreEqual("juliet@127.0.0.1 offline-1", changes[1].Name);
    }

    [TestMethod]
    [DataRow("add_roster_item", "account", "juliet", "The account must be a bare JID")]
    [DataRow("add_offline_message", "type", "headline", "The type must be chat or normal.")]
    [DataRow("add_offline_message", "stamp", "yesterday", "The stamp must be an ISO 8601 date and time")]
    public async Task RunOperationAsync_AnArgumentTheBookRefuses_IsTheStoresRefusalAndAddsNothing(string operation, string argument, string value, string reason)
    {
        await using var running = await ComposeAsync("xmpp://127.0.0.1:0/");
        var good = operation == "add_roster_item"
            ? new Dictionary<string, string> { ["account"] = "juliet@127.0.0.1", ["contact"] = "romeo@127.0.0.1" }
            : new Dictionary<string, string> { ["account"] = "juliet@127.0.0.1", ["from"] = "romeo@127.0.0.1", ["body"] = "Hi" };
        good[argument] = value;

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(running, operation, [.. good.Select(pair => (pair.Key, (object)pair.Value))]));

        StringAssert.StartsWith(refusal.Message, reason);
        Assert.HasCount(2, await ListAsync(running, "list_roster_items"));
        Assert.HasCount(2, await ListAsync(running, "list_offline_messages"));
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheXmppStore_ForgetAndPutBackTheBook()
    {
        await using var running = await ComposeAsync("xmpp://127.0.0.1:0/");
        await RunAsync(running, "add_roster_item", ("account", "juliet@127.0.0.1"), ("contact", "romeo@127.0.0.1"));
        var snapshot = await running.Stores.TakeSnapshotAsync(Xmpp, TestContext.CancellationToken);
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await running.Stores.ResetAsync(Xmpp, TestContext.CancellationToken);
        var afterReset = await ListAsync(running, "list_roster_items");
        await running.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var afterRestore = await ListAsync(running, "list_roster_items");

        CollectionAssert.AreEqual(new[] { "roster_items[", "]" }, afterReset);
        Assert.HasCount(7, afterRestore);
        Assert.IsTrue(subscription.TryRead(out var reset));
        Assert.IsTrue(subscription.TryRead(out var restored));
        Assert.AreEqual(StoreChange.Reset, ((StoreChangedEvent)reset!).Change);
        Assert.AreEqual(StoreChange.Restored, ((StoreChangedEvent)restored!).Change);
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

    private Task RunAsync(ComposedServing running, string operation, params (string Name, object Value)[] given) =>
        running.Stores.RunOperationAsync(
            Xmpp,
            operation,
            given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text((string)pair.Value), StringComparer.Ordinal),
            new RecordingWriter(),
            TestContext.CancellationToken);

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
