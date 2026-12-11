using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A <c>--tlsuser</c> on the command line makes the composed instance hold the TLS-SRP account store, salted from
/// <c>--random-seed</c> when one is given (ADR-0170 decisions 2 and 3, BL-1279). What the store does once held is
/// <c>AccountStoresTests</c> and <c>TlsSrpAccountStoreOperationsTests</c> in Composition.Stores.UnitTests.
/// </summary>
[TestClass]
public sealed class TlsSrpAccountStoreCompositionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ComposeAsync_ATlsUserWithARandomSeed_HoldsTheTlsSrpAccountStoreAfterTheAccounts()
    {
        await using var serving = await ComposeAsync("--random-seed", "7");

        Assert.AreEqual(StoreName.TlsSrpAccounts, serving.Stores.RegisteredStoreOrder[4]);
        Assert.IsNotNull(serving.Stores.TlsSrpAccounts);
    }

    [TestMethod]
    public async Task ComposeAsync_ATlsUserWithNoRandomSeed_HoldsTheTlsSrpAccountStore()
    {
        await using var serving = await ComposeAsync();

        Assert.IsNotNull(serving.Stores.TlsSrpAccounts);
        serving.Stores.AddTlsSrpAccount("carol", "pw");
        Assert.HasCount(2, serving.Stores.TlsSrpAccounts.TakeSnapshot().Entries);
    }

    [TestMethod]
    public async Task ComposeAsync_WithNoTlsUser_HoldsNoTlsSrpAccountStore()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "http://127.0.0.1:0"]).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        await using var serving = start.Serving!;

        CollectionAssert.DoesNotContain(serving.Stores.RegisteredStoreOrder.ToArray(), StoreName.TlsSrpAccounts);
    }

    private async Task<ComposedServing> ComposeAsync(params string[] options)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--tlsuser", "jsmith", "--tlspassword", "abc", "--allow-anonymous", .. options, "https://127.0.0.1:0"]).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return start.Serving!;
    }
}
