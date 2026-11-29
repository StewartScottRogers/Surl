using Surl.Content;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>
/// The key an object's metadata is kept under when a <c>--bucket</c> name stands for a content path.
/// </summary>
[TestClass]
public sealed class GcsIndexKeyTests
{
    // --bucket writes a content path percent-encoded, as ContentShareComposition does.
    [TestMethod]
    public async Task ServeAsync_ABucketWhoseContentPathIsPercentEncoded_KeepsItsObjectsMetadata()
    {
        var harness = new GcsServerHarness(
            exposure: GcsServerHarness.Writable,
            buckets: [new ContentBucket("box", "/nothing/my%20photos")]);
        harness.CreateFolder("nothing");
        harness.CreateFolder("nothing/my photos");

        await harness.SendWithBearerAndBodyAsync("PUT", "/box/doc.txt", "hello world", "x-goog-meta-colour: green");

        var head = await harness.SendWithBearerAsync("HEAD", "/box/doc.txt");
        StringAssert.StartsWith(head, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(head, "\r\nx-goog-meta-colour: green\r\n");
    }
}
