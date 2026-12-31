using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <summary>
/// <see cref="ContentStore.RequestPathThroughPeerLinks"/>: the path that names a resource once peer-made links are followed.
/// </summary>
[TestClass]
public sealed class ContentStorePathThroughPeerLinksTests
{
    private static readonly ContentCaller Caller = ContentCaller.Anonymous("http");

    private static ContentStore Store()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Path.Join(InMemoryContentFileSystem.RootPath, "a dir"));
        return new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { AllowPeerLinks = true });
    }

    [TestMethod]
    [DataRow("/into/new%20name", "/a%20dir/new%20name")]
    [DataRow("/into", "/a%20dir")]
    [DataRow("/gone", "/missing")]
    [DataRow("/loop", "/loop")]
    [DataRow("/a%20dir/x", "/a%20dir/x")]
    [DataRow("/..", "/..")]
    public void RequestPathThroughPeerLinks_FollowsEveryLink(string asked, string expected)
    {
        ContentStore store = Store();
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/into", "/a dir"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/gone", "/missing"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/loop", "/loop"));

        Assert.AreEqual(expected, store.RequestPathThroughPeerLinks(asked, Caller));
    }

    [TestMethod]
    public void RequestPathThroughPeerLinks_OfAStoreWithNoLink_IsThePathAsked()
    {
        Assert.AreEqual("/a dir/", Store().RequestPathThroughPeerLinks("/a dir/", Caller));
    }

    [TestMethod]
    public void RequestPathThroughPeerLinks_WithANullArgument_Throws()
    {
        ContentStore store = Store();

        Assert.ThrowsExactly<ArgumentNullException>(() => store.RequestPathThroughPeerLinks(null!, Caller));
        Assert.ThrowsExactly<ArgumentNullException>(() => store.RequestPathThroughPeerLinks("/", null!));
    }
}
