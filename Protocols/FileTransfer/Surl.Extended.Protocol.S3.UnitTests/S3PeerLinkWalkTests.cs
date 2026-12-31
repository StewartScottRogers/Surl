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

    [TestMethod]
    public async Task ServeAsync_PutObjectToALinkToAFile_ReplacesTheTargetKeepsTheLinkAndItsMetadata()
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendWithBodyAsync("PUT", "/bucket/link.bin", "changed", "Content-Type: text/x-sent");

        StringAssert.StartsWith(response, "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual("/bucket/d/a.txt", harness.Store.ReadLinkForTheTest("/bucket/link.bin"));
        var target = await harness.SendAsync("GET", "/bucket/d/a.txt");
        StringAssert.Contains(target, "\r\nContent-Type: text/x-sent\r\n");
        StringAssert.EndsWith(target, "\r\n\r\nchanged");
    }

    [TestMethod]
    public async Task ServeAsync_PutObjectToALinkWhoseMetadataIsRefused_RemovesTheWrittenTargetAndKeepsTheLink()
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendWithBodyAsync("PUT", "/bucket/link.bin", "changed", "Cache-Control: " + new string('a', 8300));

        StringAssert.StartsWith(response, "HTTP/1.1 400 ");
        Assert.AreEqual("/bucket/d/a.txt", harness.Store.ReadLinkForTheTest("/bucket/link.bin"));
        Assert.AreEqual(ContentEntryKind.None, harness.FileSystem.GetEntryKind(Path.Join(S3ServerHarness.Root, "bucket", "d", "a.txt")));
    }

    [TestMethod]
    public async Task ServeAsync_PutAndDeleteFolderObjectThroughADirectoryLink_StoresAndForgetsItAtTheTarget()
    {
        var harness = await HarnessWithALinkToAFileAsync();
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/bucket/folder", "/bucket/d"));

        StringAssert.StartsWith(await harness.SendAsync("PUT", "/bucket/folder/x/", "Content-Length: 0"), "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(await harness.SendAsync("GET", "/bucket?list-type=2"), "<Key>d/x/</Key>");
        StringAssert.StartsWith(await harness.SendWithBodyAsync("PUT", "/bucket/folder/x/y", "y"), "HTTP/1.1 200 OK\r\n");
        StringAssert.StartsWith(await harness.SendAsync("DELETE", "/bucket/folder/x/"), "HTTP/1.1 204 ");

        Assert.IsFalse((await harness.SendAsync("GET", "/bucket?list-type=2")).Contains("<Key>d/x/</Key>"));
    }
    [TestMethod]
    public async Task ServeAsync_DeleteFolderObjectThatIsALink_KeepsTheTargetsFolderObject()
    {
        var harness = await HarnessWithALinkToAFileAsync();
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/bucket/folder", "/bucket/d"));
        StringAssert.StartsWith(await harness.SendAsync("PUT", "/bucket/d/", "Content-Length: 0"), "HTTP/1.1 200 OK\r\n");

        StringAssert.StartsWith(await harness.SendAsync("DELETE", "/bucket/folder/"), "HTTP/1.1 204 ");

        StringAssert.Contains(await harness.SendAsync("GET", "/bucket?list-type=2"), "<Key>d/</Key>");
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
