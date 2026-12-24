using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.AzureStorage;

/// <summary>Every object metadata change the Azure Storage server makes names its exchange (BL-3001).</summary>
[TestClass]
public sealed class AzureMetadataExchangeIdTests
{
    [TestMethod]
    public async Task ServeAsync_PutBlobWithUserMetadata_RecordsMetadataStoredOnTheExchange()
    {
        var harness = Harness();

        await harness.SendWithBearerAndBodyAsync("PUT", "/photos/a.txt", "hello", "x-ms-blob-type: BlockBlob", "x-ms-meta-owner: ada");

        AssertMetadataStoredOnTheExchange(harness, expected: 1);
    }

    [TestMethod]
    public async Task ServeAsync_EveryDataLakeMetadataWrite_RecordsMetadataStoredOnTheExchange()
    {
        var harness = Harness();
        harness.ServingDataLake();

        await harness.SendWithBearerAsync("PUT", "/photos/a.txt?resource=file", "x-ms-content-type: text/plain");
        AssertMetadataStoredOnTheExchange(harness, expected: 1);
        await harness.SendWithBearerAsync("PATCH", "/photos/a.txt?action=setProperties", "x-ms-properties: owner=YWRh", "Content-Length: 0");
        AssertMetadataStoredOnTheExchange(harness, expected: 2);
        await harness.SendWithBearerAndBodyAsync("PATCH", "/photos/a.txt?action=append&position=0", "hello");
        await harness.SendWithBearerAsync("PATCH", "/photos/a.txt?action=flush&position=5");
        AssertMetadataStoredOnTheExchange(harness, expected: 3);
        await harness.SendWithBearerAsync("PUT", "/photos/b.txt?mode=legacy", "x-ms-rename-source: /photos/a.txt");
        AssertMetadataStoredOnTheExchange(harness, expected: 4);
    }

    private static AzureServerHarness Harness()
    {
        var harness = new AzureServerHarness(exposure: AzureServerHarness.Writable);
        harness.FileSystem.CreateDirectory(Path.Join(AzureServerHarness.Root, "photos"));

        return harness;
    }

    private static void AssertMetadataStoredOnTheExchange(AzureServerHarness harness, int expected)
    {
        var stored = harness.Events.Events.OfType<StoreChangedEvent>().Where(change => change.Change == StoreChange.MetadataStored).ToList();

        Assert.HasCount(expected, stored);
        Assert.IsTrue(stored.All(change => change.ExchangeId == harness.Context().ExchangeId));
    }
}
