using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// With <c>--directory</c>, peer links survive a restart in <c>&lt;data directory&gt;/.surl/links</c>
/// (ADR-0242 decision 9).
/// </summary>
[TestClass]
public sealed class LinkPersistenceCompositionTests
{
    private static readonly string LinksPath = Path.Join(Path.GetFullPath("served"), ".surl", "links");

    private readonly InMemoryContentFileSystem dataDirectory = new(TimeProvider.System);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ComposeAsync_ADataDirectory_KeepsALinkAcrossARestart()
    {
        var seams = new StartTestSeams();
        dataDirectory.CreateDirectory(Path.GetFullPath("served"));

        await using (var first = (await StartAsync(seams, "--allow-peer-links", "--directory", "served")).Serving!)
        {
            Assert.AreEqual(ContentUploadResult.Written, await first.Stores.SeedFileAsync("/a.txt", new MemoryStream("a"u8.ToArray()), TestContext.CancellationToken));
            Assert.AreEqual(ContentLinkResult.Created, first.Stores.Content.CreateLinkForTheTest("/l", "/a.txt"));
        }

        await using var second = (await StartAsync(seams, "--allow-peer-links", "--directory", "served")).Serving!;

        Assert.AreEqual("/a.txt", second.Stores.Content.ReadLinkForTheTest("/l"));
        Assert.AreEqual(ContentEntryKind.File, dataDirectory.GetEntryKind(LinksPath));
    }

    [TestMethod]
    public async Task ComposeAsync_ADataDirectoryWithMalformedLinkRecords_FailsWithCouldNotReadFileAndReleasesTheLock()
    {
        var seams = new StartTestSeams();
        dataDirectory.CreateDirectory(Path.GetFullPath("served"));
        dataDirectory.CreateDirectory(Path.GetDirectoryName(LinksPath)!);
        await using (var file = dataDirectory.CreateFileForAsyncWrite(LinksPath))
        {
            await file.WriteAsync("not link records\n"u8.ToArray(), TestContext.CancellationToken);
        }

        var start = await StartAsync(seams, "--directory", "served");

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(
            new[] { $"(37) Could not read {LinksPath}: {ContentStore.MalformedLinkRecordsReason}" },
            start.Failure.Lines.ToArray());
        Assert.IsFalse(seams.IsHeld(Path.GetFullPath("served")) || seams.IsHeld("served"));
    }

    private Task<SurlServerStart> StartAsync(StartTestSeams seams, params string[] options) =>
        SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "http://127.0.0.1:0"]),
            seams.Seams with { DataDirectoryFileSystem = dataDirectory },
            TestContext.CancellationToken);
}
