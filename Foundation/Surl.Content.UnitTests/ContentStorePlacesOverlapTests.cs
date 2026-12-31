using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <summary>
/// <see cref="ContentStore.DoPlacesOverlap"/>: whether a copy or a move would take an entry onto or into itself once
/// peer-made links are followed.
/// </summary>
[TestClass]
public sealed class ContentStorePlacesOverlapTests
{
    // /dir holds "up", a link to /dir; "/into" is another. "team" is a share on a file system of its own.
    private static ContentStore Store()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Path.Join(InMemoryContentFileSystem.RootPath, "dir"));
        var share = new ContentShare("team", InMemoryContentFileSystem.RootPath, new InMemoryContentFileSystem(TimeProvider.System));
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { AllowPeerLinks = true }, [share], []);
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/dir/up", "/dir"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/into", "/dir"));
        return store;
    }

    private static ContentPathMapping Map(ContentStore store, string path) =>
        store.MapRequestPathForCaller(path, ContentCaller.Anonymous("http"));

    [TestMethod]
    [DataRow("/dir", "/dir", true, true)]
    [DataRow("/dir", "/dir/new", true, true)]
    [DataRow("/dir/new", "/dir", true, true)]
    [DataRow("/dir/up", "/dir/new", true, true)]
    [DataRow("/dir/up", "/dir/new", false, false)]
    [DataRow("/into", "/dir/new", true, true)]
    [DataRow("/into", "/dir/new", false, false)]
    [DataRow("/dir", "/into/new", true, true)]
    [DataRow("/dir", "/into", true, false)]
    [DataRow("/dir", "/other", true, false)]
    [DataRow("/dir", "/team/dir", true, false)]
    public void DoPlacesOverlap_FollowsTheLinks(string source, string destination, bool followsSourceLink, bool expected)
    {
        ContentStore store = Store();

        Assert.AreEqual(expected, store.DoPlacesOverlap(Map(store, source), followsSourceLink, Map(store, destination)));
    }

    [TestMethod]
    [DataRow("/..", "/dir")]
    [DataRow("/dir", "/..")]
    public void DoPlacesOverlap_OfARefusedMapping_Throws(string source, string destination)
    {
        ContentStore store = Store();

        Assert.ThrowsExactly<ArgumentException>(() => store.DoPlacesOverlap(Map(store, source), true, Map(store, destination)));
    }
}
