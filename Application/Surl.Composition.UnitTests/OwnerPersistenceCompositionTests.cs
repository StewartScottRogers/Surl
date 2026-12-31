using Surl.Content;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// With <c>--directory</c>, owners and groups survive a restart in <c>&lt;data directory&gt;/.surl/owners</c>
/// (ADR-0241 decision 2); without it nothing is written.
/// </summary>
[TestClass]
public sealed class OwnerPersistenceCompositionTests
{
    private static readonly string OwnersPath = Path.Join(Path.GetFullPath("served"), ".surl", "owners");

    private readonly InMemoryContentFileSystem dataDirectory = new(TimeProvider.System);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ComposeAsync_ADataDirectory_KeepsAnOwnerAcrossARestartAndNeverServesTheFile()
    {
        var seams = new StartTestSeams();
        dataDirectory.CreateDirectory(Path.GetFullPath("served"));

        await using (var first = (await StartAsync(seams, "--directory", "served")).Serving!)
        {
            Assert.AreEqual(ContentUploadResult.Written, await first.Stores.SeedFileAsync("/a.txt", new MemoryStream("a"u8.ToArray()), TestContext.CancellationToken));
            Assert.AreEqual(ContentChangeResult.Done, first.Stores.Content.SetOwnerForTheTest("/a.txt", 1000, 100));
        }

        await using var second = (await StartAsync(seams, "--directory", "served")).Serving!;

        var content = second.Stores.Content;
        var status = content.GetEntryStatus(content.MapRequestPath("/a.txt"))!;
        Assert.AreEqual((1000u, 100u), (status.OwnerId, status.GroupId));
        Assert.AreEqual(ContentEntryKind.File, dataDirectory.GetEntryKind(OwnersPath));
        Assert.IsNull(content.GetEntryStatus(content.MapRequestPath("/.surl/owners")));
    }

    [TestMethod]
    public async Task ComposeAsync_NoDataDirectory_HoldsTheOwnersInMemoryOnly()
    {
        await using var serving = (await StartAsync(new StartTestSeams())).Serving!;

        Assert.IsNull(serving.Stores.Content.OwnerRecordsPath);
    }

    [TestMethod]
    public async Task ComposeAsync_ADataDirectoryWithMalformedOwnerRecords_FailsWithCouldNotReadFileAndReleasesTheLock()
    {
        var seams = new StartTestSeams();
        dataDirectory.CreateDirectory(Path.GetFullPath("served"));
        dataDirectory.CreateDirectory(Path.GetDirectoryName(OwnersPath)!);
        await using (var file = dataDirectory.CreateFileForAsyncWrite(OwnersPath))
        {
            await file.WriteAsync("not owner records\n"u8.ToArray(), TestContext.CancellationToken);
        }

        var start = await StartAsync(seams, "--directory", "served");

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(
            new[] { $"(37) Could not read {OwnersPath}: {ContentStore.MalformedOwnerRecordsReason}" },
            start.Failure.Lines.ToArray());
        Assert.IsFalse(seams.IsHeld(Path.GetFullPath("served")) || seams.IsHeld("served"));
    }

    private Task<SurlServerStart> StartAsync(StartTestSeams seams, params string[] options) =>
        SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "http://127.0.0.1:0"]),
            seams.Seams with { DataDirectoryFileSystem = dataDirectory },
            TestContext.CancellationToken);
}
