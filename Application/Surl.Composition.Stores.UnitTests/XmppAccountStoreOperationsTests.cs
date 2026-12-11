using Surl.Core;
using Surl.Extended.Protocol.Xmpp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>xmpp</c> store (ADR-0204) over an account book made directly, with no server started (ADR-0206, BL-2574): seeded
/// through its generic operations, read back, reset, snapshotted and restored with the instance.
/// </summary>
[TestClass]
public sealed class XmppAccountStoreOperationsTests
{
    private static readonly StoreName Xmpp = new("xmpp");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceHoldingXmpp_ListsTheFourOperationsWithTheirKinds()
    {
        await using var instance = Create();

        var xmpp = instance.Stores.DescribeStores().Single(store => store.Store == Xmpp);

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
    public async Task RunOperationAsync_SeedingARosterItemAndAnOfflineMessage_ListsThemAndPublishesSeeded()
    {
        await using var instance = Create();
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "add_roster_item", ("account", "juliet@127.0.0.1"), ("contact", "romeo@127.0.0.1"), ("name", "Romeo"), ("subscription", "both"), ("groups", "Friends\nFamily"));
        await RunAsync(instance, "add_offline_message", ("account", "juliet@127.0.0.1"), ("from", "romeo@127.0.0.1/orchard"), ("body", "Hi"), ("stamp", "2026-12-01T09:30:00Z"));

        CollectionAssert.AreEqual(
            new[] { "roster_items[", "account=juliet@127.0.0.1", "contact=romeo@127.0.0.1", "name=Romeo", "subscription=both", "groups=Friends\nFamily", "]" },
            await ListAsync(instance, "list_roster_items"));
        CollectionAssert.AreEqual(
            new[] { "offline_messages[", "id=offline-1", "account=juliet@127.0.0.1", "from=romeo@127.0.0.1/orchard", "type=chat", "body=Hi", "stamp=2026-12-01T09:30:00Z", "]" },
            await ListAsync(instance, "list_offline_messages"));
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
        await using var instance = Create();
        var good = operation == "add_roster_item"
            ? new Dictionary<string, string> { ["account"] = "juliet@127.0.0.1", ["contact"] = "romeo@127.0.0.1" }
            : new Dictionary<string, string> { ["account"] = "juliet@127.0.0.1", ["from"] = "romeo@127.0.0.1", ["body"] = "Hi" };
        good[argument] = value;

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, operation, [.. good.Select(pair => (pair.Key, (object)pair.Value))]));

        StringAssert.StartsWith(refusal.Message, reason);
        Assert.HasCount(2, await ListAsync(instance, "list_roster_items"));
        Assert.HasCount(2, await ListAsync(instance, "list_offline_messages"));
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheXmppStore_ForgetAndPutBackTheBook()
    {
        await using var instance = Create();
        await RunAsync(instance, "add_roster_item", ("account", "juliet@127.0.0.1"), ("contact", "romeo@127.0.0.1"));
        var snapshot = await instance.Stores.TakeSnapshotAsync(Xmpp, TestContext.CancellationToken);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await instance.Stores.ResetAsync(Xmpp, TestContext.CancellationToken);
        var afterReset = await ListAsync(instance, "list_roster_items");
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var afterRestore = await ListAsync(instance, "list_roster_items");

        CollectionAssert.AreEqual(new[] { "roster_items[", "]" }, afterReset);
        Assert.HasCount(7, afterRestore);
        Assert.IsTrue(subscription.TryRead(out var reset));
        Assert.IsTrue(subscription.TryRead(out var restored));
        Assert.AreEqual(StoreChange.Reset, ((StoreChangedEvent)reset!).Change);
        Assert.AreEqual(StoreChange.Restored, ((StoreChangedEvent)restored!).Change);
    }

    private static TestStoreInstance Create() =>
        TestStoreInstance.Create(
            additionalStoresOverEvents:
            [
                events => XmppAccountStoreRegistration.For(new XmppAccountBook(TimeProvider.System) { Events = events, StoreName = XmppAccountStoreRegistration.Name }, events),
            ]);

    private Task RunAsync(TestStoreInstance instance, string operation, params (string Name, object Value)[] given) =>
        instance.Stores.RunOperationAsync(
            Xmpp,
            operation,
            given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text((string)pair.Value), StringComparer.Ordinal),
            new TestStoreResultWriter(),
            TestContext.CancellationToken);

    private async Task<string[]> ListAsync(TestStoreInstance instance, string operation)
    {
        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(Xmpp, operation, new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        return [.. writer.Written];
    }
}
