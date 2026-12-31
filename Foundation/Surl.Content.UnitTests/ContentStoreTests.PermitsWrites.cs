namespace Surl.Content;

public sealed partial class ContentStoreTests
{
    [TestMethod]
    [DataRow(true, "alice", true, DisplayName = "uploads on, a writing grant")]
    [DataRow(true, "bob", false, DisplayName = "uploads on, a reading grant")]
    [DataRow(false, "alice", false, DisplayName = "uploads off")]
    public void PermitsWrites_SaysWhetherThisCallerMayWriteThere(bool allowUploads, string account, bool expected)
    {
        ContentShare share = GrantedShare(MemoryWith(), ("alice", ContentShareAccess.ReadWrite), ("bob", ContentShareAccess.Read));
        var store = new ContentStore(MemoryRoot, MemoryWith(), new ContentExposureOptions { AllowUploads = allowUploads }, [share], []);

        bool permits = store.PermitsWrites(store.MapRequestPathForCaller("/team/new", ContentCaller.ForAccount(account, "sftp")));

        Assert.AreEqual(expected, permits);
    }

    [TestMethod]
    public void PermitsWrites_ARefusedMapping_Throws()
    {
        ContentStore store = StoreWith(MemoryWith());

        Assert.ThrowsExactly<ArgumentException>(() => store.PermitsWrites(store.MapRequestPath("/a%00")));
    }
}
