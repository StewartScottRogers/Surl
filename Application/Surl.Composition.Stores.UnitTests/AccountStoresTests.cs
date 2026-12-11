using Surl.Authentication;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The proxy and TLS-SRP account stores under add, remove, reset, snapshot and restore (ADR-0170
/// decisions 2 and 3; BL-1279), over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
[TestClass]
public sealed class AccountStoresTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ProxyAccounts_WithNoProxyAccountConfigured_AreAbsentAndAnAddIsRefused()
    {
        await using var serving = TestStoreInstance.Create(allowAnonymous: true);

        CollectionAssert.DoesNotContain(serving.Stores.RegisteredStoreOrder.ToArray(), StoreName.ProxyAccounts);
        Assert.ThrowsExactly<InvalidOperationException>(() => serving.Stores.AddProxyAccount(new Account("eve", "pw")));
        Assert.ThrowsExactly<InvalidOperationException>(() => serving.Stores.RemoveProxyAccount("eve"));
    }

    [TestMethod]
    public async Task ProxyAccounts_AddRemoveResetSnapshotRestore_ArePublishedOnTheirOwnStore()
    {
        await using var serving = TestStoreInstance.Create(allowAnonymous: true, proxyAccounts: [new Account("bob", "pw")]);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var stores = serving.Stores;

        stores.AddProxyAccount(new Account("carol", "pw"));
        var snapshot = await stores.TakeSnapshotAsync(StoreKind.ProxyAccounts, TestContext.CancellationToken);
        Assert.IsTrue(stores.RemoveProxyAccount("carol"));
        Assert.IsFalse(stores.RemoveProxyAccount("carol"));
        await stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        await stores.ResetAsync(StoreKind.ProxyAccounts, TestContext.CancellationToken);

        var changes = Drain(subscription).OfType<StoreChangedEvent>().ToList();
        CollectionAssert.AreEqual(
            new StoreChangeName[] { StoreChange.AccountAdded, StoreChange.AccountRemoved, StoreChange.Restored, StoreChange.Reset },
            changes.Select(change => change.Change).ToArray());
        Assert.IsTrue(changes.All(change => change.Store == StoreKind.ProxyAccounts));
        CollectionAssert.AreEqual(
            new[] { StoreName.Content, StoreName.Mail, StoreName.Bus, StoreName.Accounts, StoreName.ProxyAccounts },
            stores.RegisteredStoreOrder.Take(5).ToArray());
    }

    [TestMethod]
    public async Task ProxyAccounts_AreNotTheServersAccounts()
    {
        await using var serving = TestStoreInstance.Create(accounts: [new Account("alice", "pw")], proxyAccounts: [new Account("bob", "pw")]);

        serving.Stores.AddProxyAccount(new Account("carol", "pw"));

        CollectionAssert.AreEqual(new[] { "alice" }, serving.Stores.Accounts.UserNames.ToArray());
    }

    [TestMethod]
    public async Task TlsSrpAccounts_WithNoTlsSrpConfigured_AreAbsentAndAnAddIsRefused()
    {
        await using var serving = TestStoreInstance.Create(allowAnonymous: true);

        CollectionAssert.DoesNotContain(serving.Stores.RegisteredStoreOrder.ToArray(), StoreName.TlsSrpAccounts);
        Assert.ThrowsExactly<InvalidOperationException>(() => serving.Stores.AddTlsSrpAccount("eve", "pw"));
        Assert.ThrowsExactly<InvalidOperationException>(() => serving.Stores.RemoveTlsSrpAccount("eve"));
    }

    [TestMethod]
    public async Task TlsSrpAccounts_AddRemoveResetSnapshotRestore_ArePublishedAfterTheAccounts()
    {
        await using var serving = TestStoreInstance.CreateWithTlsSrpAccount("jsmith", "abc");
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var stores = serving.Stores;

        stores.AddTlsSrpAccount("carol", "pw");
        var snapshot = await stores.TakeSnapshotAsync(StoreKind.TlsSrpAccounts, TestContext.CancellationToken);
        Assert.IsTrue(stores.RemoveTlsSrpAccount("carol"));
        Assert.IsFalse(stores.RemoveTlsSrpAccount("carol"));
        await stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        await stores.ResetAsync(StoreKind.TlsSrpAccounts, TestContext.CancellationToken);

        var changes = Drain(subscription).OfType<StoreChangedEvent>().ToList();
        CollectionAssert.AreEqual(
            new StoreChangeName[] { StoreChange.AccountAdded, StoreChange.AccountRemoved, StoreChange.Restored, StoreChange.Reset },
            changes.Select(change => change.Change).ToArray());
        Assert.IsTrue(changes.All(change => change.Store == StoreKind.TlsSrpAccounts));
        Assert.AreEqual(StoreName.TlsSrpAccounts, stores.RegisteredStoreOrder[4]);
    }

    [TestMethod]
    public async Task TlsSrpAccounts_ASeededAdd_GivesTheSameVerifierEachRun()
    {
        var first = SaltAndVerifierOfAddedAccount("jsmith", 7);
        var second = SaltAndVerifierOfAddedAccount("jsmith", 7);
        var other = SaltAndVerifierOfAddedAccount("jsmith", 8);
        var otherUser = SaltAndVerifierOfAddedAccount("x", 7);

        Assert.AreEqual(first, second);
        Assert.AreNotEqual(first, other);
        Assert.IsNotNull(otherUser);
    }

    private static string SaltAndVerifierOfAddedAccount(string tlsUser, long randomSeed)
    {
        var serving = TestStoreInstance.CreateWithTlsSrpAccount(tlsUser, "abc", randomSeed);
        serving.Stores.AddTlsSrpAccount("carol", "pw");
        var tlsSrp = serving.Stores.TlsSrpAccounts ?? throw new AssertFailedException("No TLS-SRP accounts.");
        var entry = tlsSrp.TakeSnapshot().Entries.Single(candidate => candidate.UserName == "carol");
        return Convert.ToHexString(entry.Salt) + ":" + Convert.ToHexString(entry.Verifier);
    }

    private static List<SurlEvent> Drain(SurlEventSubscription subscription)
    {
        List<SurlEvent> events = [];
        while (subscription.TryRead(out var next))
        {
            events.Add(next!);
        }

        return events;
    }
}
