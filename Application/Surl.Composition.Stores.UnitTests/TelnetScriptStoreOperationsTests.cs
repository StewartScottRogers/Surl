using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Telnet;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>telnet</c> store (ADR-0205) over a script made directly, with no server started (ADR-0206, BL-2574): seeded through
/// its generic operations, read back, reset, snapshotted and restored with the instance.
/// </summary>
[TestClass]
public sealed class TelnetScriptStoreOperationsTests
{
    private static readonly StoreName Telnet = new("telnet");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceHoldingTelnet_ListsTheFiveOperationsWithTheirKinds()
    {
        await using var instance = Create();

        var telnet = instance.Stores.DescribeStores().Single(store => store.Store == Telnet);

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
    public async Task RunOperationAsync_SeedingTheScript_ListsItAndPublishesSeeded()
    {
        await using var instance = Create();
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "set_banner", ("text", "Welcome"));
        await RunAsync(instance, "set_prompt", ("text", "> "));
        await RunAsync(instance, "add_reply", ("line", "show"), ("reply", "ok"), ("match", "prefix"));

        CollectionAssert.AreEqual(
            new[] { "rules[", "id=r1", "line=show", "match=prefix", "reply=ok", "]" },
            await ReadAsync(instance, "list_script"));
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
        await using var instance = Create();
        var given = new Dictionary<string, object> { ["line"] = "a", ["reply"] = "b" };
        given[argument] = value;

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, operation, [.. given.Select(pair => (pair.Key, pair.Value))]));

        StringAssert.StartsWith(refusal.Message, reason);
        CollectionAssert.AreEqual(new[] { "rules[", "]" }, await ReadAsync(instance, "list_script"));
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheTelnetStore_ForgetAndPutBackTheScript()
    {
        await using var instance = Create();
        await RunAsync(instance, "add_reply", ("line", "a"), ("reply", "b"));
        var snapshot = await instance.Stores.TakeSnapshotAsync(Telnet, TestContext.CancellationToken);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await instance.Stores.ResetAsync(Telnet, TestContext.CancellationToken);
        var afterReset = await ReadAsync(instance, "list_script");
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var afterRestore = await ReadAsync(instance, "list_script");

        CollectionAssert.AreEqual(new[] { "rules[", "]" }, afterReset);
        Assert.HasCount(6, afterRestore);
        Assert.IsTrue(subscription.TryRead(out var reset));
        Assert.IsTrue(subscription.TryRead(out var restored));
        Assert.AreEqual(StoreChange.Reset, ((StoreChangedEvent)reset!).Change);
        Assert.AreEqual(StoreChange.Restored, ((StoreChangedEvent)restored!).Change);
    }

    [TestMethod]
    public async Task ReadLines_AfterANoteOfALine_ListsWhatWasSentAndWhichRuleAnswered()
    {
        var script = new TelnetScript();
        script.AddReply("a", "b", null);
        script.Answer("a"u8);
        script.Answer("z"u8);
        var writer = new TestStoreResultWriter();
        var operation = TelnetScriptStoreRegistration.Operations(script).Single(candidate => candidate.Name == "read_lines");

        await operation.RunAsync(StoreArgumentValues.Check(operation, new Dictionary<string, StoreArgumentValue>()), writer, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "lines[", "text=a", "rule=r1", "text=z", "rule=", "]" }, writer.Written.ToArray());
    }

    private static TestStoreInstance Create() =>
        TestStoreInstance.Create(
            additionalStoresOverEvents:
            [
                events => TelnetScriptStoreRegistration.For(new TelnetScript { Events = events, StoreName = TelnetScriptStoreRegistration.Name }, events),
            ]);

    private Task RunAsync(TestStoreInstance instance, string operation, params (string Name, object Value)[] given) =>
        instance.Stores.RunOperationAsync(
            Telnet,
            operation,
            given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text((string)pair.Value), StringComparer.Ordinal),
            new TestStoreResultWriter(),
            TestContext.CancellationToken);

    private async Task<string[]> ReadAsync(TestStoreInstance instance, string operation)
    {
        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(Telnet, operation, new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        return [.. writer.Written];
    }
}
