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

    [TestMethod]
    public async Task ServeAsync_PutObjectToALinkToAFile_ReplacesTheTargetKeepsTheLinkAndItsMetadata()
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendWithBearerAndBodyAsync("PUT", "/bucket/link.bin", "changed", "Content-Type: text/x-sent");

        StringAssert.StartsWith(response, "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual("/bucket/d/a.txt", harness.Store.ReadLinkForTheTest("/bucket/link.bin"));
        var target = await harness.SendWithBearerAsync("GET", "/bucket/d/a.txt");
        StringAssert.Contains(target, "\r\nContent-Type: text/x-sent\r\n");
        StringAssert.EndsWith(target, "\r\n\r\nchanged");
    }

    [TestMethod]
    public async Task ServeAsync_PutObjectToALinkWhoseMetadataIsRefused_RemovesTheWrittenTargetAndKeepsTheLink()
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendWithBearerAndBodyAsync("PUT", "/bucket/link.bin", "changed", "Cache-Control: " + new string('a', 8300));

        StringAssert.StartsWith(response, "HTTP/1.1 400 ");
        Assert.AreEqual("/bucket/d/a.txt", harness.Store.ReadLinkForTheTest("/bucket/link.bin"));
        Assert.AreEqual(ContentEntryKind.None, harness.FileSystem.GetEntryKind(Path.Join(GcsServerHarness.Root, "bucket", "d", "a.txt")));
    }

    [TestMethod]
    public async Task ServeAsync_PatchObjectThroughALinkToAFile_ChangesTheTargetsMetadata()
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendWithBearerAndBodyAsync("PATCH", "/storage/v1/b/bucket/o/link.bin", "{\"contentType\":\"text/x-sent\"}", "Content-Type: application/json");

        StringAssert.StartsWith(response, "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual("/bucket/d/a.txt", harness.Store.ReadLinkForTheTest("/bucket/link.bin"));
        StringAssert.Contains(await harness.SendWithBearerAsync("HEAD", "/bucket/d/a.txt"), "\r\nContent-Type: text/x-sent\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_PutFolderObjectThroughADirectoryLink_StoresItAtTheTarget()
    {
        var harness = await HarnessWithALinkToAFileAsync();
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/bucket/folder", "/bucket/d"));

        StringAssert.StartsWith(await harness.SendWithBearerAsync("PUT", "/bucket/folder/x/", "Content-Length: 0"), "HTTP/1.1 200 OK\r\n");

        StringAssert.Contains(await harness.SendWithBearerAsync("GET", "/bucket"), "<Key>d/x/</Key>");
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
