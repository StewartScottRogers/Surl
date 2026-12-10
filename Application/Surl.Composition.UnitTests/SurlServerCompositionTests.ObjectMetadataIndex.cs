using Surl.Cli;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

public sealed partial class SurlServerCompositionTests
{
    private static readonly string IndexPathUnderServed =
        Path.Join(Path.GetFullPath("served"), ".surl", ObjectMetadataIndex.ObjectsFolderName, ObjectMetadataIndex.IndexFileName);

    [TestMethod]
    public async Task LoadServiceStateAsync_WithADataDirectory_KeepsTheIndexInItsSurlFolder()
    {
        var (state, failureMessage) = await LoadServiceStateOverAsync(
            new SurlCommandLine { DataDirectory = "served" }, new InMemoryContentFileSystem(TimeProvider.System));

        Assert.IsNull(failureMessage);
        Assert.AreEqual(IndexPathUnderServed, state!.ObjectMetadataIndex.IndexPath);
    }

    [TestMethod]
    public async Task LoadServiceStateAsync_WithoutADataDirectory_HoldsTheIndexInMemoryOnly()
    {
        var (state, _) = await LoadServiceStateOverAsync(new SurlCommandLine(), new InMemoryContentFileSystem(TimeProvider.System));

        Assert.IsNull(state!.ObjectMetadataIndex.IndexPath);
    }

    [TestMethod]
    public async Task ComposeAsync_ADataDirectoryWithAMalformedObjectIndex_FailsWithCouldNotReadFile()
    {
        var seams = new StartTestSeams().Seams with { DataDirectoryFileSystem = FileSystemWithMalformedIndex() };

        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "http://127.0.0.1:0"), seams, TestContext.CancellationToken);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(
            new[] { $"(37) Could not read {IndexPathUnderServed}: {ObjectMetadataIndex.MalformedIndexReason}" },
            start.Failure.Lines.ToArray());
    }

    private static InMemoryContentFileSystem FileSystemWithMalformedIndex()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Path.GetDirectoryName(IndexPathUnderServed)!);
        using (var file = fileSystem.CreateFileForAsyncWrite(IndexPathUnderServed))
        {
            file.Write("not an index\n"u8);
        }

        return fileSystem;
    }
}
