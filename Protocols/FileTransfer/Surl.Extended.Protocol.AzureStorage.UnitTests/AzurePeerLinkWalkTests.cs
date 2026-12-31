using System.Text.RegularExpressions;
using Surl.Content;

namespace Surl.Extended.Protocol.AzureStorage;

/// <summary>
/// The container and filesystem walks never enter a directory reached through a peer-made link, and a Data Lake delete
/// acts on a link itself (ADR-0242 decisions 5 and 8).
/// </summary>
[TestClass]
public sealed class AzurePeerLinkWalkTests
{
    private static AzureServerHarness Harness(IReadOnlyList<ContentShare>? shares = null)
    {
        var harness = new AzureServerHarness(exposure: AzureServerHarness.Writable with { AllowPeerLinks = true }, shares: shares);
        harness.CreateFolder("photos");
        harness.CreateFolder("photos/d");
        harness.CreateFolder("photos/d/sub");
        harness.WriteFile("photos/d/a.txt", "a");
        harness.WriteFile("photos/keep.txt", "k");
        return harness;
    }

    private static void Link(AzureServerHarness harness, string path, string target) =>
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest(path, target));

    private static ContentEntryKind KindOf(AzureServerHarness harness, params string[] parts) =>
        harness.FileSystem.GetEntryKind(Path.Join([AzureServerHarness.Root, .. parts]));

    [TestMethod]
    public async Task ServeAsync_ListBlobsWithALinkToItsOwnParent_ListsNothingThroughIt()
    {
        var harness = Harness();
        Link(harness, "/photos/d/up", "/photos/d");

        var response = await harness.SendWithBearerAsync("GET", "/photos?restype=container&comp=list");

        CollectionAssert.AreEqual(
            new[] { "d/a.txt", "keep.txt" },
            Regex.Matches(response, "<Name>([^<]*)</Name>").Select(match => match.Groups[1].Value).ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_ListPathsRecursivelyWithALinkToItsOwnParent_ListsNothingThroughIt()
    {
        var harness = Harness().ServingDataLake();
        Link(harness, "/photos/d/up", "/photos/d");

        var response = await harness.SendWithBearerAsync("GET", "/photos?resource=filesystem&recursive=true");

        CollectionAssert.AreEqual(
            new[] { "d", "d/a.txt", "d/sub", "d/up", "keep.txt" },
            Regex.Matches(response, "\"name\":\"([^\"]*)\"").Select(match => match.Groups[1].Value).ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_DeleteDirectoryRecursivelyHoldingLinks_RemovesThemAndLeavesTheTargets()
    {
        var harness = Harness().ServingDataLake();
        Link(harness, "/photos/d/up", "/photos");
        Link(harness, "/photos/d/kept", "/photos/keep.txt");
        Link(harness, "/photos/d/gone", "/photos/missing");
        Link(harness, "/photos/d/sub/gone", "/photos/missing");

        var response = await harness.SendWithBearerAsync("DELETE", "/photos/d?recursive=true");

        StringAssert.StartsWith(response, "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual(ContentEntryKind.None, KindOf(harness, "photos", "d"));
        Assert.AreEqual(ContentEntryKind.File, KindOf(harness, "photos", "keep.txt"));
    }

    [TestMethod]
    [DataRow("/photos/up?recursive=true", "/photos/up", DisplayName = "a directory link")]
    [DataRow("/photos/up/?recursive=true", "/photos/up", DisplayName = "a directory link with a trailing slash")]
    [DataRow("/photos/gone", "/photos/gone", DisplayName = "a dangling link")]
    public async Task ServeAsync_DeletePathThatIsALink_RemovesOnlyTheLink(string request, string link)
    {
        var harness = Harness().ServingDataLake();
        Link(harness, "/photos/up", "/photos/d");
        Link(harness, "/photos/gone", "/photos/missing");

        var response = await harness.SendWithBearerAsync("DELETE", request);

        StringAssert.StartsWith(response, "HTTP/1.1 200 OK\r\n");
        Assert.IsNull(harness.Store.ReadLinkForTheTest(link));
        Assert.AreEqual(ContentEntryKind.File, KindOf(harness, "photos", "d", "a.txt"));
    }

    [TestMethod]
    public async Task ServeAsync_DeleteRecursivelyInAReadOnlyShare_Is403AndTheLinkStays()
    {
        var shareFileSystem = new InMemoryContentFileSystem(new FixedTimeProvider(AzureServerHarness.Now));
        shareFileSystem.CreateDirectory(Path.Join(AzureServerHarness.Root, "d"));
        var harness = Harness([new ContentShare("shared", AzureServerHarness.Root, shareFileSystem) { IsReadOnly = true }]).ServingDataLake();
        Link(harness, "/shared/d/gone", "/photos/missing");

        var response = await harness.SendWithBearerAsync("DELETE", "/shared/d?recursive=true");

        StringAssert.StartsWith(response, "HTTP/1.1 403 ");
        Assert.AreEqual("/photos/missing", harness.Store.ReadLinkForTheTest("/shared/d/gone"));
    }

    [TestMethod]
    public async Task ServeAsync_ListBlobsWithALinkToAFile_ListsItWithTheTargetsSize()
    {
        var harness = await HarnessWithALinkToAFileAsync();

        var response = await harness.SendWithBearerAsync("GET", "/bucket?restype=container&comp=list");

        StringAssert.Matches(response, new Regex("<Name>link\\.bin</Name>(?:(?!</Blob>).)*<Content-Length>5</Content-Length>"));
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
    private static async Task<AzureServerHarness> HarnessWithALinkToAFileAsync()
    {
        var harness = new AzureServerHarness(exposure: AzureServerHarness.Writable with { AllowPeerLinks = true });
        harness.CreateFolder("bucket");
        harness.CreateFolder("bucket/d");
        StringAssert.StartsWith(await harness.SendWithBearerAndBodyAsync("PUT", "/bucket/d/a.txt", "hello", "Content-Type: text/x-target", "x-ms-blob-type: BlockBlob"), "HTTP/1.1 201 Created\r\n");
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/bucket/link.bin", "/bucket/d/a.txt"));
        return harness;
    }
}
