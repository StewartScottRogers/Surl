using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// <see cref="StoreOrdering"/>: the derived load, reset, snapshot and restore order (ADR-0200, decision 3;
/// BL-2468), over test-only stores, with no network.
/// </summary>
[TestClass]
public sealed class StoreOrderingTests
{
    private static readonly string[] ResetOrder =
    [
        "content", "mail", "bus", "accounts", "proxy_accounts", "tls_srp_accounts", "keyspace", "directory",
        "exchanges", "producers", "sessions", "zones", "uploads",
    ];

    private static readonly string[] LoadOrder =
    [
        "bus", "mail", "accounts", "proxy_accounts", "tls_srp_accounts", "keyspace", "directory", "content",
        "producers", "sessions", "zones", "exchanges", "uploads",
    ];

    [TestMethod]
    public void DeriveResetOrder_StoresNothingOrders_StayInRegistrationOrder()
    {
        var stores = new[] { Store("zeta"), Store("alpha"), Store("mid") };

        CollectionAssert.AreEqual(new[] { "zeta", "alpha", "mid" }, NamesOf(StoreOrdering.DeriveResetOrder(stores)));
        CollectionAssert.AreEqual(new[] { "zeta", "alpha", "mid" }, NamesOf(StoreOrdering.DeriveLoadOrder(stores)));
    }

    [TestMethod]
    public void DeriveResetOrder_AChain_PutsEachStoreAfterItsDependency()
    {
        var stores = new[] { Store("c", dependencies: ["b"]), Store("b", dependencies: ["a"]), Store("a") };

        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, NamesOf(StoreOrdering.DeriveResetOrder(stores)));
    }

    [TestMethod]
    public void DeriveResetOrder_ADiamond_PutsDependenciesFirstAndKeepsTheRestInRegistrationOrder()
    {
        var stores = new[]
        {
            Store("top", dependencies: ["left", "right"]),
            Store("right", dependencies: ["base"]),
            Store("left", dependencies: ["base"]),
            Store("base"),
        };

        CollectionAssert.AreEqual(new[] { "base", "right", "left", "top" }, NamesOf(StoreOrdering.DeriveResetOrder(stores)));
    }

    [TestMethod]
    public void DeriveResetOrder_IgnoresLoadsAfter_ButDeriveLoadOrderHonoursIt()
    {
        var stores = new[] { Store("first", loadsAfter: ["second"]), Store("second") };

        CollectionAssert.AreEqual(new[] { "first", "second" }, NamesOf(StoreOrdering.DeriveResetOrder(stores)));
        CollectionAssert.AreEqual(new[] { "second", "first" }, NamesOf(StoreOrdering.DeriveLoadOrder(stores)));
    }

    [TestMethod]
    public void DeriveLoadOrder_HonoursDependenciesToo()
    {
        var stores = new[] { Store("first", dependencies: ["second"]), Store("second") };

        CollectionAssert.AreEqual(new[] { "second", "first" }, NamesOf(StoreOrdering.DeriveLoadOrder(stores)));
    }

    [TestMethod]
    public void DeriveResetOrder_ACycle_IsRefusedNamingTheStoresInTheCycleInRegistrationOrder()
    {
        var stores = new[]
        {
            Store("calendar", dependencies: ["notes"]),
            Store("free"),
            Store("notes", dependencies: ["calendar"]),
            Store("after_the_cycle", dependencies: ["notes"]),
        };

        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(() => StoreOrdering.DeriveResetOrder(stores));

        Assert.AreEqual("The stores depend on each other in a cycle: calendar, notes.", refusal.Message);
        Assert.AreEqual(new StoreName("calendar"), refusal.Store);
        Assert.IsInstanceOfType<InvalidOperationException>(refusal);
    }

    [TestMethod]
    public void DeriveLoadOrder_ACycleThroughLoadsAfter_IsRefused()
    {
        var stores = new[] { Store("a", loadsAfter: ["a"]) };

        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(() => StoreOrdering.DeriveLoadOrder(stores));

        Assert.AreEqual("The stores depend on each other in a cycle: a.", refusal.Message);
        CollectionAssert.AreEqual(new[] { "a" }, NamesOf(StoreOrdering.DeriveResetOrder(stores)));
    }

    [TestMethod]
    public void DeriveResetOrder_ADependencyNoStoreRegisters_IsRefused()
    {
        var stores = new[] { Store("calendar", dependencies: ["nope"]) };

        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(() => StoreOrdering.DeriveResetOrder(stores));

        Assert.AreEqual("The store 'calendar' depends on 'nope', which no store registers.", refusal.Message);
        Assert.AreEqual(new StoreName("calendar"), refusal.Store);
    }

    [TestMethod]
    public void DeriveLoadOrder_ALoadsAfterNoStoreRegisters_IsRefused()
    {
        var stores = new[] { Store("calendar", loadsAfter: ["nope"]) };

        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(() => StoreOrdering.DeriveLoadOrder(stores));

        Assert.AreEqual("The store 'calendar' depends on 'nope', which no store registers.", refusal.Message);
    }

    [TestMethod]
    public void DeriveResetOrder_TheBuiltInDeclarations_GiveTodaysResetAndSnapshotOrder()
    {
        CollectionAssert.AreEqual(ResetOrder, NamesOf(StoreOrdering.DeriveResetOrder(BuiltIns())));
    }

    [TestMethod]
    public void DeriveLoadOrder_TheBuiltInDeclarations_GiveTodaysLoadOrderAndTheSixFileReadersInTheirRelativeOrder()
    {
        var loaded = NamesOf(StoreOrdering.DeriveLoadOrder(BuiltIns()));
        var fileReaders = new[] { "bus", "mail", "directory", "content", "zones", "exchanges" };

        CollectionAssert.AreEqual(LoadOrder, loaded);
        CollectionAssert.AreEqual(fileReaders, loaded.Where(fileReaders.Contains).ToArray());
    }

    private static string[] NamesOf(IReadOnlyList<ISurlStore> stores) =>
        stores.Select(store => store.Name.Text).ToArray();

    private static ISurlStore[] BuiltIns() =>
    [
        Store("content", loadsAfter: ["directory"]),
        Store("mail", loadsAfter: ["bus"]),
        Store("bus"),
        Store("accounts"),
        Store("proxy_accounts"),
        Store("tls_srp_accounts"),
        Store("keyspace"),
        Store("directory", loadsAfter: ["mail"]),
        Store("exchanges", loadsAfter: ["zones"]),
        Store("producers"),
        Store("sessions"),
        Store("zones", loadsAfter: ["content"]),
        Store("uploads"),
    ];

    private static DeclaringStore Store(string name, string[]? dependencies = null, string[]? loadsAfter = null) =>
        new(new StoreName(name), Names(dependencies), Names(loadsAfter));

    private static StoreName[] Names(string[]? texts) => (texts ?? []).Select(text => new StoreName(text)).ToArray();

    private sealed class DeclaringStore(StoreName name, IReadOnlyList<StoreName> dependencies, IReadOnlyList<StoreName> loadsAfter)
        : ISurlStore
    {
        public StoreName Name => name;

        public IReadOnlyList<StoreName> Dependencies => dependencies;

        public IReadOnlyList<StoreName> LoadsAfter => loadsAfter;

        public IReadOnlyList<StoreAgreement> Agreements => [];

        public string? FolderName => null;

        public Task ResetAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
