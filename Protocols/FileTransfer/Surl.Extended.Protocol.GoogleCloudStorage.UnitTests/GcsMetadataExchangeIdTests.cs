using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>Every object metadata change the Cloud Storage server makes names its exchange (BL-3001).</summary>
[TestClass]
public sealed class GcsMetadataExchangeIdTests
{
    [TestMethod]
    public async Task ServeAsync_EveryMetadataWrite_RecordsMetadataStoredOnTheExchange()
    {
        var harness = new GcsServerHarness(exposure: GcsServerHarness.Writable);
        harness.CreateFolder("photos");

        await harness.SendWithBearerAndBodyAsync("PUT", "/photos/a.txt", "hello", "x-goog-meta-owner: ada");
        AssertMetadataStoredOnTheExchange(harness, expected: 1);
        await harness.SendWithBearerAndBodyAsync("PATCH", "/storage/v1/b/photos/o/a.txt", "{\"metadata\":{\"k\":\"v\"}}");
        AssertMetadataStoredOnTheExchange(harness, expected: 2);
        await harness.SendWithBearerAndBodyAsync("PUT", "/photos/dir/", string.Empty);
        AssertMetadataStoredOnTheExchange(harness, expected: 3);
    }

    private static void AssertMetadataStoredOnTheExchange(GcsServerHarness harness, int expected)
    {
        var stored = harness.Events.Events.OfType<StoreChangedEvent>().Where(change => change.Change == StoreChange.MetadataStored).ToList();

        Assert.HasCount(expected, stored);
        Assert.IsTrue(stored.All(change => change.ExchangeId == 1L));
    }
}
