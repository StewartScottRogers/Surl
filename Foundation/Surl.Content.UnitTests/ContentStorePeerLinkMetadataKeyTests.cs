using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <summary>
/// <see cref="ContentStore.ObjectMetadataKeyAfterLinks"/>: the object metadata of what a peer-made link reaches is
/// kept under the target's key (ADR-0242 decision 8).
/// </summary>
[TestClass]
public sealed class ContentStorePeerLinkMetadataKeyTests
{
    private static ContentStore Store()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var shareFileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        Write(fileSystem, "a.txt");
        Write(shareFileSystem, "s.txt");
        var store = new ContentStore(
            InMemoryContentFileSystem.RootPath,
            fileSystem,
            new ContentExposureOptions { AllowPeerLinks = true },
            [new ContentShare("shared", InMemoryContentFileSystem.RootPath, shareFileSystem)],
            []);
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/link", "/a.txt"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/shared/out", "/a.txt"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/in", "/shared/s.txt"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/toroot", "/"));
        return store;
    }

    private static void Write(InMemoryContentFileSystem fileSystem, string name)
    {
        using Stream stream = fileSystem.CreateFileForAsyncWrite(Path.Join(InMemoryContentFileSystem.RootPath, name));
        stream.Write(Encoding.UTF8.GetBytes("a"));
    }

    private static string? KeyOf(string requestPath)
    {
        ContentStore store = Store();
        ContentPathMapping mapping = store.MapRequestPathForCaller(requestPath, ContentCaller.Anonymous("http"));
        return store.ObjectMetadataKeyAfterLinks(mapping, "named");
    }

    [TestMethod]
    [DataRow("/a.txt", "named", DisplayName = "no link: the key the caller named")]
    [DataRow("/link", "a.txt", DisplayName = "a link: the target's key")]
    [DataRow("/shared/out", "a.txt", DisplayName = "a link in a share to the root")]
    [DataRow("/in", null, DisplayName = "a link into a share the caller reads: not indexed")]
    public void ObjectMetadataKeyAfterLinks_IsTheKeyOfWhatIsReached(string requestPath, string? expected) =>
        Assert.AreEqual(expected, KeyOf(requestPath));

    [TestMethod]
    public void ObjectMetadataKeyAfterLinks_ThroughALinkToTheRoot_HasNoKey()
    {
        ContentStore store = Store();
        ContentPathMapping mapping = store.MapRequestPathForCaller("/toroot", ContentCaller.Anonymous("http"));

        Assert.IsNull(store.ObjectMetadataKeyAfterLinks(mapping, "named"));
    }

    [TestMethod]
    public void ObjectMetadataKeyAfterLinks_IntoAShareTheCallerMayNotRead_IsTheHiddenShareNamesKey()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var store = new ContentStore(
            InMemoryContentFileSystem.RootPath,
            fileSystem,
            new ContentExposureOptions { AllowPeerLinks = true },
            [new ContentShare("team", InMemoryContentFileSystem.RootPath, fileSystem) { Grants = new Dictionary<string, ContentShareAccess> { ["bob"] = ContentShareAccess.Read } }],
            []);
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/link", "/team/s.txt"));
        ContentPathMapping mapping = store.MapRequestPathForCaller("/link", ContentCaller.Anonymous("http"));

        Assert.AreEqual(".surl/hidden-share-names/team/s.txt", store.ObjectMetadataKeyAfterLinks(mapping, "named"));
    }

    [TestMethod]
    public void ObjectMetadataKeyAfterLinks_OfARefusedMapping_Throws()
    {
        ContentStore store = Store();
        ContentPathMapping refused = store.MapRequestPathForCaller("/..", ContentCaller.Anonymous("http"));

        Assert.ThrowsExactly<ArgumentException>(() => store.ObjectMetadataKeyAfterLinks(refused, "named"));
    }
}
