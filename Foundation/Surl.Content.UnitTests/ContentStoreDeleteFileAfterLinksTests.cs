using System.Text;

namespace Surl.Content;

/// <summary>
/// <see cref="ContentStore.DeleteFileAfterLinks"/>: behind a peer-made link the target is deleted and the link stays
/// (ADR-0242 decision 8).
/// </summary>
[TestClass]
public sealed class ContentStoreDeleteFileAfterLinksTests
{
    private static ContentStore Store(out InMemoryContentFileSystem fileSystem)
    {
        fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Path.Join(InMemoryContentFileSystem.RootPath, "d"));
        using (var file = fileSystem.CreateFileForAsyncWrite(Path.Join(InMemoryContentFileSystem.RootPath, "d", "a.txt")))
        {
            file.Write(Encoding.UTF8.GetBytes("a"));
        }

        var exposure = new ContentExposureOptions { AllowUploads = true, AllowPeerLinks = true };
        return new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, exposure);
    }

    [TestMethod]
    [DataRow("/link.txt", DisplayName = "through a link")]
    [DataRow("/d/a.txt", DisplayName = "the file itself")]
    public void DeleteFileAfterLinks_DeletesTheFileReachedAndKeepsTheLink(string requestPath)
    {
        var store = Store(out _);
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/link.txt", "/d/a.txt"));

        var deleted = store.DeleteFileAfterLinks(store.MapRequestPath(requestPath));

        Assert.AreEqual(ContentChangeResult.Done, deleted);
        Assert.AreEqual(ContentEntryKind.None, store.MapRequestPath("/d/a.txt").EntryKind);
        Assert.AreEqual("/d/a.txt", store.ReadLinkForTheTest("/link.txt"));
    }

    [TestMethod]
    public void DeleteFileAfterLinks_OfARefusedMapping_Throws()
    {
        var store = Store(out _);

        Assert.ThrowsExactly<ArgumentException>(() => store.DeleteFileAfterLinks(store.MapRequestPath("/..")));
    }
}
