using System.Text.RegularExpressions;
using Surl.Content;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>List Objects never enters a folder reached through a peer-made link (ADR-0242 decision 5).</summary>
[TestClass]
public sealed class GcsPeerLinkWalkTests
{
    [TestMethod]
    public async Task ServeAsync_BucketWithALinkToItsOwnParent_ListsNothingThroughIt()
    {
        var harness = new GcsServerHarness(exposure: GcsServerHarness.Writable with { AllowPeerLinks = true });
        harness.CreateFolder("photos");
        harness.CreateFolder("photos/d");
        harness.WriteFile("photos/d/a.txt", "a");
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/photos/d/up", "/photos/d"));

        var response = await harness.SendWithBearerAsync("GET", "/photos");

        CollectionAssert.AreEqual(
            new[] { "d/a.txt" },
            Regex.Matches(response, "<Key>([^<]*)</Key>").Select(match => match.Groups[1].Value).ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_ListObjectsWithALinkToAFile_ListsItWithTheTargetsSize()
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendWithBearerAsync("GET", "/bucket");

        StringAssert.Matches(response, new Regex("<Key>link\\.bin</Key>(?:(?!</Contents>).)*<Size>5</Size>"));
    }

    [TestMethod]
    [DataRow("GET", "hello")]
    [DataRow("HEAD", "")]
    public async Task ServeAsync_ReadingALinkToAFile_AnswersTheTargetWithItsStoredMetadata(string method, string body)
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendWithBearerAsync(method, "/bucket/link.bin");

        StringAssert.StartsWith(response, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(response, "\r\nContent-Type: text/x-target\r\n");
        StringAssert.Contains(response, "\r\nContent-Length: 5\r\n");
        StringAssert.EndsWith(response, "\r\n\r\n" + body);
    }

    // bucket/link.bin names bucket/d/a.txt, which was put with a Content-Type of its own.
    private static async Task<GcsServerHarness> HarnessWithALinkToAFileAsync()
    {
        var harness = new GcsServerHarness(exposure: GcsServerHarness.Writable with { AllowPeerLinks = true });
        harness.CreateFolder("bucket");
        harness.CreateFolder("bucket/d");
        StringAssert.StartsWith(await harness.SendWithBearerAndBodyAsync("PUT", "/bucket/d/a.txt", "hello", "Content-Type: text/x-target"), "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/bucket/link.bin", "/bucket/d/a.txt"));
        return harness;
    }
}
