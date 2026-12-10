using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2523: a store operation that fails on the caller's input is a refusal, not a raw exception.
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task RunStoreOperationAsync_APutFileOfAPathTheStoreRejects_ThrowsSurlStoreOperationRefusedException()
    {
        await using var server = await StartForStoreOperationsAsync();

        var refused = await Assert.ThrowsAsync<SurlStoreOperationRefusedException>(() => server.RunStoreOperationAsync(
            StoreName.Content,
            "put_file",
            StoreArguments(("request_path", StoreArgumentValue.Text("/../x.txt")), ("contents", StoreArgumentValue.Bytes("a"u8.ToArray()))),
            TestContext.CancellationToken));

        Assert.AreEqual(StoreName.Content, refused.Store);
        Assert.AreEqual("put_file", refused.Operation);
        StringAssert.EndsWith(refused.Refusal, "The path is not one a request may name (DotSegment).");
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_AMalformedZone_ThrowsSurlStoreOperationRefusedException()
    {
        await using var server = await SurlServer.StartAsync(LookupOptions(DnsUrl), new ApiTestSeams().Host, TestContext.CancellationToken);

        var refused = await Assert.ThrowsAsync<SurlStoreOperationRefusedException>(() => server.RunStoreOperationAsync(
            StoreName.Zones,
            "add_zone",
            StoreArguments(("apex", StoreArgumentValue.Text("bad.test")), ("zone_file_text", StoreArgumentValue.Text("this is not a zone file"))),
            TestContext.CancellationToken));

        Assert.AreEqual(StoreName.Zones, refused.Store);
        Assert.AreEqual("add_zone", refused.Operation);
        Assert.IsEmpty(await server.Zones.ListAsync(TestContext.CancellationToken));
    }
}
