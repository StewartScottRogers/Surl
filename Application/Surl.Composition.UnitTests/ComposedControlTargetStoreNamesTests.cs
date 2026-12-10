using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The store names the control endpoint accepts are the stores the composed instance registers (ADR-0200 decisions 1
/// and 4, BL-2463). No network: the instances are composed and never served.
/// </summary>
[TestClass]
public sealed class ComposedControlTargetStoreNamesTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task StoreNames_AnHttpOnlyInstance_AreExactlyTheRegisteredStoresAndHoldNoKeyspace()
    {
        await using var serving = await ComposeAsync("http://127.0.0.1:0/");
        var target = new ComposedControlTarget(serving.Events, serving.Faults, serving.Stores);

        CollectionAssert.AreEqual(serving.Stores.RegisteredStoreOrder.ToArray(), target.StoreNames.ToArray());
        CollectionAssert.Contains(target.StoreNames.ToArray(), StoreName.Content);
        CollectionAssert.DoesNotContain(target.StoreNames.ToArray(), StoreName.Keyspace);
    }

    [TestMethod]
    public async Task StoreNames_AnInstanceServingRedis_AreExactlyTheRegisteredStoresAndHoldTheKeyspace()
    {
        await using var serving = await ComposeAsync("redis://127.0.0.1:0/");
        var target = new ComposedControlTarget(serving.Events, serving.Faults, serving.Stores);

        CollectionAssert.AreEqual(serving.Stores.RegisteredStoreOrder.ToArray(), target.StoreNames.ToArray());
        CollectionAssert.Contains(target.StoreNames.ToArray(), StoreName.Keyspace);
    }

    private async Task<ComposedServing> ComposeAsync(string listenUrl)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", listenUrl], ["redis"]).CommandLine!,
            new StartTestSeams().Seams with { AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        return start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure?.Lines ?? []));
    }
}
