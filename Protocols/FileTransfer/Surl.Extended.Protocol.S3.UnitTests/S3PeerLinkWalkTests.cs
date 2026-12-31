using System.Text.RegularExpressions;
using Surl.Content;

namespace Surl.Extended.Protocol.S3;

/// <summary>ListObjectsV2 never enters a folder reached through a peer-made link (ADR-0242 decision 5).</summary>
[TestClass]
public sealed class S3PeerLinkWalkTests
{
    [TestMethod]
    public async Task ServeAsync_BucketWithALinkToItsOwnParent_ListsNothingThroughIt()
    {
        var harness = new S3ServerHarness(exposure: S3ServerHarness.Writable with { AllowPeerLinks = true });
        harness.CreateFolder("bucket");
        harness.CreateFolder("bucket/d");
        harness.WriteFile("bucket/d/a.txt", "a");
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/bucket/d/up", "/bucket/d"));

        var response = await harness.SendAsync("GET", "/bucket?list-type=2");

        CollectionAssert.AreEqual(
            new[] { "d/a.txt" },
            Regex.Matches(response, "<Key>([^<]*)</Key>").Select(match => match.Groups[1].Value).ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_ListObjectsV2WithALinkToAFile_ListsItWithTheTargetsSize()
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendAsync("GET", "/bucket?list-type=2");

        StringAssert.Matches(response, new Regex("<Key>link\\.bin</Key>(?:(?!</Contents>).)*<Size>5</Size>"));
    }

    [TestMethod]
    [DataRow("GET", "hello")]
    [DataRow("HEAD", "")]
    public async Task ServeAsync_ReadingALinkToAFile_AnswersTheTargetWithItsStoredMetadata(string method, string body)
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendAsync(method, "/bucket/link.bin");

        StringAssert.StartsWith(response, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(response, "\r\nContent-Type: text/x-target\r\n");
        StringAssert.Contains(response, "\r\nContent-Length: 5\r\n");
        StringAssert.EndsWith(response, "\r\n\r\n" + body);
    }

    // bucket/link.bin names bucket/d/a.txt, which was put with a Content-Type of its own.
    private static async Task<S3ServerHarness> HarnessWithALinkToAFileAsync()
    {
        var harness = new S3ServerHarness(exposure: S3ServerHarness.Writable with { AllowPeerLinks = true });
        harness.CreateFolder("bucket");
        harness.CreateFolder("bucket/d");
        StringAssert.StartsWith(await harness.SendWithBodyAsync("PUT", "/bucket/d/a.txt", "hello", "Content-Type: text/x-target"), "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/bucket/link.bin", "/bucket/d/a.txt"));
        return harness;
    }
}
