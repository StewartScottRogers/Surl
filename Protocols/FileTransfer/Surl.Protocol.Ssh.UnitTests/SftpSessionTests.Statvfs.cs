using Surl.Content;
using static Surl.Protocol.Ssh.SftpTestPackets;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Protocol.Ssh;

/// <summary>
/// <c>SSH_FXP_EXTENDED statvfs@openssh.com</c> at channel level (ADR-0241, decision 1): the reply
/// is fixed figures, with the read-only bit from the store's configuration, and nothing about the
/// host.
/// </summary>
public sealed partial class SftpSessionTests
{
    private const byte Extended = 200;
    private const string Statvfs = "statvfs@openssh.com";

    [TestMethod]
    public async Task Statvfs_ExistingPathWithUploadsOn_IsTheAdrsFiguresByteForByte()
    {
        var run = await RunAsync(Store(UploadsOn, clock), Request(Extended, 7, Text(Statvfs), Text("/")));

        byte[] expected =
        [
            0, 0, 0, 0x5D, 0xC9, 0, 0, 0, 7,
            0, 0, 0, 0, 0, 0, 0x10, 0, // f_bsize 4096
            0, 0, 0, 0, 0, 0, 0x10, 0, // f_frsize 4096
            0, 0, 0, 0, 0x10, 0, 0, 0, // f_blocks 268435456
            0, 0, 0, 0, 0x10, 0, 0, 0, // f_bfree
            0, 0, 0, 0, 0x10, 0, 0, 0, // f_bavail
            0, 0, 0, 0, 0, 0x10, 0, 0, // f_files 1048576
            0, 0, 0, 0, 0, 0x10, 0, 0, // f_ffree
            0, 0, 0, 0, 0, 0x10, 0, 0, // f_favail
            0, 0, 0, 0, 0, 0, 0, 0, // f_fsid
            0, 0, 0, 0, 0, 0, 0, 2, // f_flag: no setuid
            0, 0, 0, 0, 0, 0, 0, 0xFF, // f_namemax 255
        ];
        CollectionAssert.AreEqual(expected, run.Replies.Single());
        Assert.IsFalse(run.Notes.Any(note => note.Contains("EXTENDED", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("/a.txt", DisplayName = "a file")]
    [DataRow("/dir/", DisplayName = "a directory")]
    [DataRow("", DisplayName = "the home directory")]
    public async Task Statvfs_AnyExistingEntry_IsTheSameFigures(string path)
    {
        var run = await RunAsync(Store(UploadsOn, clock), Request(Extended, 1, Text(Statvfs), Text(path)));

        CollectionAssert.AreEqual(StatvfsReply(1, 2), run.Replies.Single());
    }

    [TestMethod]
    public async Task Statvfs_UploadsOff_SaysReadOnly()
    {
        var run = await RunAsync(Store(new(), clock), Request(Extended, 1, Text(Statvfs), Text("/a.txt")));

        CollectionAssert.AreEqual(StatvfsReply(1, 3), run.Replies.Single());
    }

    [TestMethod]
    public async Task Statvfs_AReadOnlyFileWhereUploadsAreAllowed_DoesNotSayReadOnly()
    {
        var run = await RunAsync(StoreWithReadOnlyFile(UploadsOn, clock), Request(Extended, 1, Text(Statvfs), Text("/a.txt")));

        CollectionAssert.AreEqual(StatvfsReply(1, 2), run.Replies.Single());
    }

    [TestMethod]
    [DataRow(true, null, 3ul, DisplayName = "a readonly share")]
    [DataRow(false, ContentShareAccess.Read, 3ul, DisplayName = "share access granting only reading")]
    [DataRow(false, ContentShareAccess.ReadWrite, 2ul, DisplayName = "share access granting writing")]
    public async Task Statvfs_InAShare_SaysWhetherThePeerMayWriteThere(bool readOnly, ContentShareAccess? everyone, ulong flags)
    {
        var store = StoreWithShare(new ContentShare("team", InMemoryContentFileSystem.RootPath, ShareFiles())
        {
            IsReadOnly = readOnly,
            Grants = everyone is { } access ? new Dictionary<string, ContentShareAccess> { [ContentShare.EveryoneMember] = access } : null,
        });

        var run = await RunAsync(store, Request(Extended, 1, Text(Statvfs), Text("/team/s.txt")));

        CollectionAssert.AreEqual(StatvfsReply(1, flags), run.Replies.Single());
    }

    [TestMethod]
    [DataRow("/missing", DisplayName = "a missing entry")]
    [DataRow("/.hidden.txt", DisplayName = "a hidden entry")]
    [DataRow("/.surl/lock", DisplayName = "the service state folder")]
    [DataRow("/a:b", DisplayName = "a path the store refuses")]
    public async Task Statvfs_AbsentOrHiddenPath_IsNoSuchFile(string path)
    {
        var run = await RunAsync(Store(UploadsOn, clock), Request(Extended, 1, Text(Statvfs), Text(path)));

        CollectionAssert.AreEqual(Status(1, 2, "No such file"), run.Replies.Single());
        CollectionAssert.Contains(run.Notes, $"SFTP EXTENDED {Statvfs} {path} -> NO_SUCH_FILE: answered as absent");
    }

    [TestMethod]
    public async Task Statvfs_InAShareTheCallerHasNoGrantIn_IsNoSuchFile()
    {
        var store = StoreWithShare(new ContentShare("team", InMemoryContentFileSystem.RootPath, ShareFiles())
        {
            Grants = new Dictionary<string, ContentShareAccess>(),
        });

        var run = await RunAsync(store, Request(Extended, 1, Text(Statvfs), Text("/team/s.txt")));

        CollectionAssert.AreEqual(Status(1, 2, "No such file"), run.Replies.Single());
    }

    [TestMethod]
    public async Task Statvfs_ThatDoesNotParse_IsBadMessageAndTheSessionGoesOn()
    {
        var run = await RunAsync(
            Store(UploadsOn, clock),
            Request(Extended, 1),
            Request(Extended, 2, Text(Statvfs)),
            Request(Extended, 3, Text(Statvfs), UInt32(9), Ascii("/")),
            Request(Extended, 4, Text(Statvfs), Text("/"), [0]),
            Request(Extended, 5, Text(Statvfs), Text("/")));

        foreach (var id in new uint[] { 1, 2, 3, 4 })
        {
            CollectionAssert.AreEqual(Status(id, 5, "Bad message"), run.Replies[(int)id - 1]);
        }

        CollectionAssert.AreEqual(StatvfsReply(5, 2), run.Replies[4]);
    }

    [TestMethod]
    [DataRow("fstatvfs@openssh.com")]
    [DataRow("STATVFS@openssh.com")]
    [DataRow("hardlink@openssh.com")]
    public async Task Extended_AnyOtherExtension_IsExtensionNotSupported(string name)
    {
        var run = await RunAsync(Store(UploadsOn, clock), Request(Extended, 1, Text(name), Text("/"), Text("/b")));

        CollectionAssert.AreEqual(Status(1, 8, "Extension not supported"), run.Replies.Single());
        CollectionAssert.Contains(run.Notes, $"SFTP EXTENDED {name} -> OP_UNSUPPORTED");
    }

    private static InMemoryContentFileSystem ShareFiles()
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        WriteFile(files, "shared\n", "s.txt");

        return files;
    }

    private ContentStore StoreWithShare(ContentShare share) =>
        new(InMemoryContentFileSystem.RootPath, new InMemoryContentFileSystem(clock), UploadsOn, [share], []);
}
