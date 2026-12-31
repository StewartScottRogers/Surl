using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <summary>
/// <see cref="ContentStore.ListPeerLinksWhateverTheListingSwitchSays"/>: the links a recursive delete removes, listed
/// whether or not listings are on (ADR-0242 decision 5).
/// </summary>
[TestClass]
public sealed class ContentStorePeerLinkDeleteListingTests
{
    private static ContentStore Store()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Path.Join(InMemoryContentFileSystem.RootPath, "dir"));
        using (Stream stream = fileSystem.CreateFileForAsyncWrite(Path.Join(InMemoryContentFileSystem.RootPath, "a.txt")))
        {
            stream.Write(Encoding.UTF8.GetBytes("a"));
        }

        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { AllowPeerLinks = true });
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/dir/gone", "/missing"));
        return store;
    }

    private static ContentPathMapping Map(ContentStore store, string path) =>
        store.MapRequestPathForCaller(path, ContentCaller.Anonymous("http"));

    [TestMethod]
    public void WithListingOff_ADanglingLinkIsStillListed()
    {
        ContentStore store = Store();

        IReadOnlyList<ContentDirectoryEntry> links = store.ListPeerLinksWhateverTheListingSwitchSays(Map(store, "/dir"), CancellationToken.None);

        Assert.AreEqual("gone", links.Single().Name);
        Assert.IsEmpty(store.ListPeerLinks(Map(store, "/dir"), CancellationToken.None));
    }

    [TestMethod]
    public void OfAFile_IsEmpty()
    {
        ContentStore store = Store();

        Assert.IsEmpty(store.ListPeerLinksWhateverTheListingSwitchSays(Map(store, "/a.txt"), CancellationToken.None));
    }

    [TestMethod]
    public void WhenCancelled_Throws()
    {
        ContentStore store = Store();

        Assert.ThrowsExactly<OperationCanceledException>(
            () => store.ListPeerLinksWhateverTheListingSwitchSays(Map(store, "/dir"), new CancellationToken(canceled: true)));
    }
}
