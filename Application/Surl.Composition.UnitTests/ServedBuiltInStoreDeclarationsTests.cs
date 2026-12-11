using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Every built-in registration of a started server, the broker, session and upload stores its composed servers add
/// included, declares what ADR-0200 decision 3's table lists for it. The registrations are built from the composed
/// servers, which is why these tests start one; the declarations of the core stores alone are
/// <c>BuiltInStoreDeclarationsTests</c> in Composition.Stores.UnitTests.
/// </summary>
[TestClass]
public sealed class ServedBuiltInStoreDeclarationsTests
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
    public async Task RegisteredStores_OnlyTheMailStore_DeclaresAnAgreementAndItIsWithTheAccounts()
    {
        await using var serving = await StartAsync("dns://127.0.0.1:5300/", "ldap://127.0.0.1:3389/");

        var withAgreements = serving.Stores.RegisteredStores.Where(store => store.Agreements.Count > 0).ToList();

        Assert.AreEqual(1, withAgreements.Count);
        Assert.AreEqual(StoreName.Mail, withAgreements[0].Name);
        Assert.AreEqual(StoreName.Accounts, withAgreements[0].Agreements.Single().Partner);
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
