using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.S3;

/// <summary>Every object metadata change the S3 server makes names its exchange (BL-3001).</summary>
[TestClass]
public sealed class S3MetadataExchangeIdTests
{
    [TestMethod]
    public async Task ServeAsync_PutObjectWithUserMetadata_RecordsMetadataStoredOnTheExchange()
    {
        var harness = Harness();

        var response = await harness.SendWithBodyAsync("PUT", "/photos/a.txt", "hello", "x-amz-meta-owner: ada");

        StringAssert.StartsWith(response, "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual(1L, ChangeOf(harness, StoreChange.MetadataStored).ExchangeId);
    }

    [TestMethod]
    public async Task ServeAsync_PutAndDeleteOfAFolderObject_RecordsBothOnTheExchange()
    {
        var harness = Harness();

        var put = await harness.SendWithBodyAsync("PUT", "/photos/dir/", string.Empty, "x-amz-meta-owner: ada");
        var stored = ChangeOf(harness, StoreChange.MetadataStored);
        var delete = await harness.SendAsync("DELETE", "/photos/dir/");

        StringAssert.StartsWith(put, "HTTP/1.1 200 OK\r\n");
        StringAssert.StartsWith(delete, "HTTP/1.1 204 No Content\r\n");
        Assert.AreEqual(1L, stored.ExchangeId);
        Assert.IsTrue(harness.Events.Events.OfType<StoreChangedEvent>().Where(change => change.Change == StoreChange.Deleted).Any());
        Assert.IsTrue(harness.Events.Events.OfType<StoreChangedEvent>().All(change => change.ExchangeId == 1L));
    }

    private static S3ServerHarness Harness()
    {
        var harness = new S3ServerHarness(exposure: S3ServerHarness.Writable);
        harness.CreateFolder("photos");

        return harness;
    }

    private static StoreChangedEvent ChangeOf(S3ServerHarness harness, StoreChange change) =>
        harness.Events.Events.OfType<StoreChangedEvent>().Single(published => published.Change == change);
}
