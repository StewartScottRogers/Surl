using System.Reflection;
using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Extended.Protocol.DnsQuery;

namespace Surl.Api;

// BL-2531: a refused zone seed keeps the store's own exception as its cause, and a failure that is no refusal is not
// relabelled as one.
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task Zones_AddZoneAsync_AZoneTheStoreRefuses_KeepsTheStoresExceptionAsTheInnerException()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(LookupOptions(DnsUrl), seams.Host, TestContext.CancellationToken);

        var exception = await Assert.ThrowsExactlyAsync<SurlSeedRefusedException>(
            () => server.Zones.AddZoneAsync("other.com", "not a zone", TestContext.CancellationToken));

        Assert.IsInstanceOfType<DnsZoneFileException>(exception.InnerException);
    }

    [TestMethod]
    public async Task Zones_AddZoneAsync_WithNoDnsListenUrl_KeepsTheInvalidOperationAsTheInnerException()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(LookupOptions(RedisUrl), seams.Host, TestContext.CancellationToken);

        var exception = await Assert.ThrowsExactlyAsync<SurlSeedRefusedException>(
            () => server.Zones.AddZoneAsync("example.com", ExampleZone, TestContext.CancellationToken));

        Assert.IsInstanceOfType<InvalidOperationException>(exception.InnerException);
    }

    [TestMethod]
    public async Task Zones_SeedAsync_AFailureThatIsNoRefusal_PropagatesAsItIs()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(LookupOptions(DnsUrl), seams.Host, TestContext.CancellationToken);
        var stores = (ComposedStores)typeof(SurlServerZones)
            .GetField("stores", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server.Zones)!;

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => SurlServerZones.SeedAsync(stores, null!, ExampleZone, keepOnReset: false, TestContext.CancellationToken));
    }
}
