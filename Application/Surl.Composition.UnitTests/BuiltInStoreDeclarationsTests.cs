using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Every built-in registration is an <see cref="ISurlStore"/> declaring what ADR-0200 decision 3's table lists for it:
/// no dependencies, the <c>LoadsAfter</c> chain that pins the load order, and the mail store's agreement with the
/// accounts.
/// </summary>
[TestClass]
public sealed class BuiltInStoreDeclarationsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RegisteredStores_EveryBuiltIn_DeclaresNoDependenciesAndTheTablesLoadsAfter()
    {
        await using var serving = await StartAsync("redis://127.0.0.1:6379/", "dns://127.0.0.1:5300/", "ldap://127.0.0.1:3389/");

        var stores = serving.Stores.RegisteredStores;

        foreach (var store in stores)
        {
            CollectionAssert.AreEqual(
                BuiltInStoreOrder.Before(store.Name).ToArray(),
                store.Dependencies.ToArray(),
                store.Name.Text);
            Assert.IsNull(store.FolderName, store.Name.Text);
        }

        AssertLoadsAfter(stores, StoreName.Content, StoreName.Directory);
        AssertLoadsAfter(stores, StoreName.Mail, StoreName.Bus);
        AssertLoadsAfter(stores, StoreName.Directory, StoreName.Mail);
        AssertLoadsAfter(stores, StoreName.Zones, StoreName.Content);
        AssertLoadsAfter(stores, StoreName.Bus);
        AssertLoadsAfter(stores, StoreName.Accounts);
        AssertLoadsAfter(stores, StoreName.Keyspace);
        AssertLoadsAfter(stores, StoreName.Sessions);
        AssertLoadsAfter(stores, StoreName.Uploads);
    }

    [TestMethod]
    public async Task RegisteredStores_RegisteredInReverse_DeriveTheSameResetOrder()
    {
        await using var serving = await StartAsync("redis://127.0.0.1:6379/", "dns://127.0.0.1:5300/", "ldap://127.0.0.1:3389/");

        var derived = StoreOrdering.DeriveResetOrder([.. serving.Stores.RegisteredStores.Reverse()]);

        CollectionAssert.AreEqual(serving.Stores.RegisteredStoreOrder.ToArray(), derived.Select(store => store.Name).ToArray());
        Assert.IsGreaterThan(4, derived.Count);
    }

    [TestMethod]
    public void BuiltInStoreOrder_ANameThatIsNotABuiltIn_HasNothingBeforeItAndIsNotOptional()
    {
        Assert.AreEqual(0, BuiltInStoreOrder.Before(new StoreName("calendar")).Count);
        Assert.IsFalse(BuiltInStoreOrder.IsOptional(new StoreName("calendar")));
        Assert.IsFalse(BuiltInStoreOrder.IsOptional(StoreName.Accounts));
        Assert.IsTrue(BuiltInStoreOrder.IsOptional(StoreName.Exchanges));
    }

    [TestMethod]
    public async Task RegisteredStores_OnlyTheMailStore_DeclaresAnAgreementAndItIsWithTheAccounts()
    {
        await using var serving = await StartAsync("dns://127.0.0.1:5300/", "ldap://127.0.0.1:3389/");

        var withAgreements = serving.Stores.RegisteredStores.Where(store => store.Agreements.Count > 0).ToList();

        Assert.AreEqual(1, withAgreements.Count);
        Assert.AreEqual(StoreName.Mail, withAgreements[0].Name);
        Assert.AreEqual(StoreName.Accounts, withAgreements[0].Agreements.Single().Partner);
    }

    [TestMethod]
    public async Task MailAgreement_AgreeAsync_RunsOverTheMailStoreAndTheAccounts()
    {
        await using var serving = await StartAsync("http://127.0.0.1:0/");
        var agreement = serving.Stores.RegisteredStores.Single(store => store.Name == StoreName.Mail).Agreements.Single();

        await agreement.AgreeAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task RegisteredStores_ABuiltIn_LoadsAndSavesNothingAndPairsItsSnapshotWithItsRestore()
    {
        await using var serving = await StartAsync("http://127.0.0.1:0/");
        var accounts = serving.Stores.RegisteredStores.Single(store => store.Name == StoreName.Accounts);
        var folder = new InMemoryStoreFolder();

        await accounts.LoadAsync(new StoreLoadContext(folder, folder), TestContext.CancellationToken);
        await accounts.SaveAsync(folder, TestContext.CancellationToken);
        var snapshot = await accounts.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken);
        await snapshot.RestoreAsync(TestContext.CancellationToken);

        Assert.AreEqual(0, snapshot.ByteCount);
        Assert.AreEqual(0, (await folder.ListAsync(string.Empty, TestContext.CancellationToken)).Count);
    }

    private static void AssertLoadsAfter(IReadOnlyList<ISurlStore> stores, StoreName store, params StoreName[] expected)
    {
        var declared = stores.Single(candidate => candidate.Name == store).LoadsAfter;

        CollectionAssert.AreEqual(expected, declared.ToArray(), store.Text);
    }

    private async Task<ComposedServing> StartAsync(params string[] listenUrls)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", .. listenUrls], ["redis", "dns"]).CommandLine!, new StartTestSeams().Seams with { AreExtensionsTurnedOn = true }, TestContext.CancellationToken);
        return start.Serving ?? throw new AssertFailedException("The start was refused: " + string.Join(" ", start.Failure?.Lines ?? []));
    }
}
