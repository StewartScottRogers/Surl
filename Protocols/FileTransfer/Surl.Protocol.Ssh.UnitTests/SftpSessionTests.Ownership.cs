using Surl.Content;
using static Surl.Protocol.Ssh.SftpTestPackets;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Protocol.Ssh;

/// <summary>
/// <c>SETSTAT</c> and <c>FSETSTAT</c> with <c>UIDGID</c>, and the owners <c>ATTRS</c> and
/// <c>longname</c> report (ADR-0241, decisions 2 and 3): the content store's own record, never the
/// host's.
/// </summary>
public sealed partial class SftpSessionTests
{
    private const byte SetStatType = 9;
    private const byte HandleSetStatType = 10;
    private const byte StatType = 17;
    private const byte HandleStatType = 8;

    [TestMethod]
    public async Task SetStat_Owners_IsSuccessAndStatReportsThem()
    {
        var run = await RunAsync(WritableStore(), Request(SetStatType, 1, Text("/a.txt"), Owners(1000, 1001)), Request(StatType, 2, Text("/a.txt")));

        CollectionAssert.AreEqual(Status(1, 0, "Success"), run.Replies[0]);
        CollectionAssert.AreEqual(OwnedAttributesReply(2, 1000, 1001, 12, RegularFile, WrittenAt), run.Replies[1]);
        CollectionAssert.Contains(run.Notes, "SFTP SETSTAT /a.txt -> OK");
    }

    [TestMethod]
    public async Task SetStat_OwnersOfADirectory_AreKept()
    {
        var run = await RunAsync(WritableStore(), Request(SetStatType, 1, Text("/dir"), Owners(5, 0)), Request(StatType, 2, Text("/dir")));

        CollectionAssert.AreEqual(Status(1, 0, "Success"), run.Replies[0]);
        CollectionAssert.AreEqual(OwnedAttributesReply(2, 5, 0, 0, Directory, WrittenAt), run.Replies[1]);
    }

    [TestMethod]
    public async Task SetStat_OwnersBackToZero_LeavesTheAttributesWithoutThem()
    {
        var run = await RunAsync(
            WritableStore(),
            Request(SetStatType, 1, Text("/a.txt"), Owners(7, 7)),
            Request(SetStatType, 2, Text("/a.txt"), Owners(0, 0)),
            Request(StatType, 3, Text("/a.txt")));

        CollectionAssert.AreEqual(AttributesReply(3, 12, RegularFile, WrittenAt), run.Replies[2]);
    }

    [TestMethod]
    public async Task SetStat_OwnersOfAReadOnlyFile_AreKept()
    {
        var run = await RunAsync(StoreWithReadOnlyFile(UploadsOn, clock), Request(SetStatType, 1, Text("/a.txt"), Owners(1, 2)));

        CollectionAssert.AreEqual(Status(1, 0, "Success"), run.Replies.Single());
    }

    [TestMethod]
    [DataRow(1000u, 0u, "1000 surl", DisplayName = "an owner only")]
    [DataRow(0u, 1000u, "surl 1000", DisplayName = "a group only")]
    [DataRow(uint.MaxValue, 2u, "4294967295 2", DisplayName = "both")]
    public async Task ReadDir_AnOwnedFile_ShowsItsIdsInTheLongNameAndTheAttributes(uint owner, uint group, string shown)
    {
        var store = WritableStore(UploadsOn with { ListDirectories = true });

        var run = await RunAsync(store, Request(SetStatType, 1, Text("/dir/b.txt"), Owners(owner, group)), Request(11, 2, Text("/dir")), Request(12, 3, Handle(0)));

        var longName = SftpReply.LongName(new ContentDirectoryEntry("b.txt", ContentEntryKind.File, 4, WrittenAt), clock.GetUtcNow())
            .Replace("surl surl", shown, StringComparison.Ordinal);
        CollectionAssert.AreEqual(
            Framed(104, UInt32(3), UInt32(1), Text("b.txt"), Text(longName), OwnedAttributes(owner, group, 4, RegularFile, WrittenAt)),
            run.Replies[2]);
    }

    [TestMethod]
    public async Task HandleSetStat_OwnersOnAReadHandle_ApplyAtOnce()
    {
        var run = await RunAsync(
            WritableStore(),
            Open(1, "/a.txt"),
            Request(HandleSetStatType, 2, Handle(0), Owners(3, 4)),
            Request(HandleStatType, 3, Handle(0)));

        CollectionAssert.AreEqual(Status(2, 0, "Success"), run.Replies[1]);
        CollectionAssert.AreEqual(OwnedAttributesReply(3, 3, 4, 12, RegularFile, WrittenAt), run.Replies[2]);
    }

    [TestMethod]
    public async Task HandleSetStat_OwnersOnAnUpload_AreReportedByFstatAndAppliedAtClose()
    {
        var run = await RunAsync(
            WritableStore(),
            Open(1, "/new.txt", CurlUpload),
            Request(HandleSetStatType, 2, Handle(0), Owners(3, 4)),
            Request(StatType, 3, Text("/new.txt")),
            Request(HandleStatType, 4, Handle(0)),
            Request(HandleSetStatType, 5, Handle(0), Times(1000)),
            Close(6, 0),
            Request(StatType, 7, Text("/new.txt")));

        CollectionAssert.AreEqual(Status(2, 0, "Success"), run.Replies[1]);
        CollectionAssert.AreEqual(Status(3, 2, "No such file"), run.Replies[2]);
        CollectionAssert.AreEqual(OwnedAttributesReply(4, 3, 4, 0, RegularFile, clock.GetUtcNow()), run.Replies[3]);
        CollectionAssert.AreEqual(OwnedAttributesReply(7, 3, 4, 0, RegularFile, DateTimeOffset.FromUnixTimeSeconds(1000)), run.Replies[6]);
    }

    [TestMethod]
    public async Task HandleStat_AnUploadOverAnOwnedFile_ReportsItsOwners()
    {
        var run = await RunAsync(
            WritableStore(),
            Request(SetStatType, 1, Text("/a.txt"), Owners(8, 9)),
            Open(2, "/a.txt", CurlUpload),
            Request(HandleStatType, 3, Handle(0)),
            Close(4, 0));

        CollectionAssert.AreEqual(OwnedAttributesReply(3, 8, 9, 0, RegularFile, clock.GetUtcNow()), run.Replies[2]);
    }

    [TestMethod]
    public async Task HandleSetStat_OwnersOnADiscardedUpload_ApplyNothing()
    {
        var run = await RunAsync(
            WritableStore(UploadsOn with { MaxUploadBytes = 12 }),
            Open(1, "/a.txt", CurlAppend),
            Request(HandleSetStatType, 2, Handle(0), Owners(3, 4)),
            Write(3, 0, 0, "x"),
            Close(4, 0),
            Request(StatType, 5, Text("/a.txt")));

        CollectionAssert.AreEqual(Status(4, 4, "File too large"), run.Replies[3]);
        CollectionAssert.AreEqual(AttributesReply(5, 12, RegularFile, WrittenAt), run.Replies[4]);
    }

    [TestMethod]
    public async Task SetStat_OwnersWithUploadsOff_IsPermissionDeniedAndChangesNothing()
    {
        var run = await RunAsync(
            WritableStore(new()),
            Request(SetStatType, 1, Text("/a.txt"), Owners(1, 1)),
            Open(2, "/a.txt"),
            Request(HandleSetStatType, 3, Handle(0), Owners(1, 1)),
            Request(StatType, 4, Text("/a.txt")));

        CollectionAssert.AreEqual(Status(1, 3, "Permission denied"), run.Replies[0]);
        CollectionAssert.AreEqual(Status(3, 3, "Permission denied"), run.Replies[2]);
        CollectionAssert.AreEqual(AttributesReply(4, 12, RegularFile, WrittenAt), run.Replies[3]);
    }

    [TestMethod]
    [DataRow(true, null, DisplayName = "a readonly share")]
    [DataRow(false, ContentShareAccess.Read, DisplayName = "share access granting only reading")]
    public async Task SetStat_OwnersInAShareThePeerMayNotWrite_IsPermissionDenied(bool readOnly, ContentShareAccess? everyone)
    {
        var store = StoreWithShare(new ContentShare("team", InMemoryContentFileSystem.RootPath, ShareFiles())
        {
            IsReadOnly = readOnly,
            Grants = everyone is { } access ? new Dictionary<string, ContentShareAccess> { [ContentShare.EveryoneMember] = access } : null,
        });

        var run = await RunAsync(store, Request(SetStatType, 1, Text("/team/s.txt"), Owners(1, 1)));

        CollectionAssert.AreEqual(Status(1, 3, "Permission denied"), run.Replies.Single());
    }

    [TestMethod]
    public async Task SetStat_OwnersOfAMissingPath_IsNoSuchFile()
    {
        var run = await RunAsync(WritableStore(), Request(SetStatType, 1, Text("/missing.txt"), Owners(1, 1)));

        CollectionAssert.AreEqual(Status(1, 2, "No such file"), run.Replies.Single());
    }

    [TestMethod]
    public async Task SetStat_OwnersBesideASizeThatCannotBeSet_ChangesNothing()
    {
        var run = await RunAsync(
            WritableStore(),
            Request(SetStatType, 1, Text("/dir"), UInt32(3), UInt64(1), UInt32(1), UInt32(1)),
            Request(StatType, 2, Text("/dir")));

        CollectionAssert.AreEqual(Status(1, 4, "Is a directory"), run.Replies[0]);
        CollectionAssert.AreEqual(AttributesReply(2, 0, Directory, WrittenAt), run.Replies[1]);
    }

    [TestMethod]
    public async Task SetStat_OwnersWithSizeAndTime_AppliesAll()
    {
        var run = await RunAsync(
            WritableStore(),
            Request(SetStatType, 1, Text("/a.txt"), UInt32(0x0B), UInt64(5), UInt32(6), UInt32(7), UInt32(0), UInt32(1000)),
            Request(StatType, 2, Text("/a.txt")));

        CollectionAssert.AreEqual(OwnedAttributesReply(2, 6, 7, 5, RegularFile, DateTimeOffset.FromUnixTimeSeconds(1000)), run.Replies[1]);
    }

    private static byte[] Owners(uint owner, uint group) => Concat(UInt32(2), UInt32(owner), UInt32(group));

    private static byte[] OwnedAttributes(uint owner, uint group, ulong size, uint permissions, DateTimeOffset written)
    {
        var seconds = UInt32((uint)written.ToUnixTimeSeconds());

        return Concat(UInt32(0x0F), UInt64(size), UInt32(owner), UInt32(group), UInt32(permissions), seconds, seconds);
    }

    private static byte[] OwnedAttributesReply(uint id, uint owner, uint group, ulong size, uint permissions, DateTimeOffset written) =>
        Framed(105, UInt32(id), OwnedAttributes(owner, group, size, permissions, written));
}
