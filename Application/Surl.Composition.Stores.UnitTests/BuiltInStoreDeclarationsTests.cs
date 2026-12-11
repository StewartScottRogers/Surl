using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The core built-in registrations are <see cref="ISurlStore"/>s declaring what ADR-0200 decision 3's table lists for
/// them: the order names that are not built in, the mail store's agreement with the accounts, and a built-in's empty
/// load and save. The declarations of the stores a started server adds are <c>ServedBuiltInStoreDeclarationsTests</c> in Composition.UnitTests.
/// </summary>
[TestClass]
public sealed class BuiltInStoreDeclarationsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void BuiltInStoreOrder_ANameThatIsNotABuiltIn_HasNothingBeforeItAndIsNotOptional()
    {
        Assert.AreEqual(0, BuiltInStoreOrder.Before(new StoreName("calendar")).Count);
        Assert.IsFalse(BuiltInStoreOrder.IsOptional(new StoreName("calendar")));
        Assert.IsFalse(BuiltInStoreOrder.IsOptional(StoreName.Accounts));
        Assert.IsTrue(BuiltInStoreOrder.IsOptional(StoreName.Exchanges));
    }

    [TestMethod]
    public async Task MailAgreement_AgreeAsync_RunsOverTheMailStoreAndTheAccounts()
    {
        await using var serving = TestStoreInstance.Create(allowAnonymous: true);
        var agreement = serving.Stores.RegisteredStores.Single(store => store.Name == StoreName.Mail).Agreements.Single();

        await agreement.AgreeAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task RegisteredStores_ABuiltIn_LoadsAndSavesNothingAndPairsItsSnapshotWithItsRestore()
    {
        await using var serving = TestStoreInstance.Create(allowAnonymous: true);
        var accounts = serving.Stores.RegisteredStores.Single(store => store.Name == StoreName.Accounts);
        var folder = new InMemoryStoreFolder();

        await accounts.LoadAsync(new StoreLoadContext(folder, folder), TestContext.CancellationToken);
        await accounts.SaveAsync(folder, TestContext.CancellationToken);
        var snapshot = await accounts.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken);
        await snapshot.RestoreAsync(TestContext.CancellationToken);

        Assert.AreEqual(0, snapshot.ByteCount);
        Assert.AreEqual(0, (await folder.ListAsync(string.Empty, TestContext.CancellationToken)).Count);
    }
}
