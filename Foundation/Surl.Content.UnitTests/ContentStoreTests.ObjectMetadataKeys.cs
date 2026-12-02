using Surl.Protocol.Abstractions;

namespace Surl.Content;

public sealed partial class ContentStoreTests
{
    // "team" is a share only alice is granted, so Bob is denied it (ADR-0194, Amendment 1).
    [TestMethod]
    [DataRow("nothing/doc.txt")]
    [DataRow("a.txt")]
    [DataRow("TEAM/doc.txt")]
    public void ObjectMetadataKeyFor_APathNamingNoShare_IsThePath(string path)
    {
        (ContentStore store, _, _) = StoreHidingTeam("none");

        Assert.AreEqual(path, store.ObjectMetadataKeyFor(path, Bob));
        Assert.AreEqual(path, store.ObjectMetadataKeyFor(path, Alice));
    }

    [TestMethod]
    [DataRow("team")]
    [DataRow("team/doc.txt")]
    public void ObjectMetadataKeyFor_UnderTheNameOfAShareTheCallerMayNotRead_IsUnderTheHiddenShareNames(string path)
    {
        (ContentStore store, _, _) = StoreHidingTeam("none");

        Assert.AreEqual(".surl/hidden-share-names/" + path, store.ObjectMetadataKeyFor(path, Bob));
    }

    [TestMethod]
    public void ObjectMetadataKeyFor_InAShareTheCallerMayRead_IsNone()
    {
        (ContentStore store, _, _) = StoreHidingTeam("none");

        Assert.IsNull(store.ObjectMetadataKeyFor("team/doc.txt", Alice));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("team/")]
    [DataRow("a/../b")]
    [DataRow(".surl/objects/index")]
    [DataRow(".surl/hidden-share-names/team/doc.txt")]
    public void ObjectMetadataKeyFor_APathTheIndexCannotKey_IsNone(string path)
    {
        (ContentStore store, _, _) = StoreHidingTeam("none");

        Assert.IsNull(store.ObjectMetadataKeyFor(path, Bob));
    }

    [TestMethod]
    public void ObjectMetadataKeyFor_APathTooLongToKeepUnderTheHiddenShareNames_IsNone()
    {
        (ContentStore store, _, _) = StoreHidingTeam("none");
        string longest = "team/" + new string('x', ushort.MaxValue - "team/".Length);

        Assert.IsTrue(ObjectMetadataIndex.IsValidKey(longest));
        Assert.IsNull(store.ObjectMetadataKeyFor(longest, Bob));
    }

    [TestMethod]
    public void ObjectMetadataKeyFor_ANullArgument_Throws()
    {
        (ContentStore store, _, _) = StoreHidingTeam("none");

        Assert.ThrowsExactly<ArgumentNullException>(() => store.ObjectMetadataKeyFor(null!, Bob));
        Assert.ThrowsExactly<ArgumentNullException>(() => store.ObjectMetadataKeyFor("a.txt", null!));
    }
}
