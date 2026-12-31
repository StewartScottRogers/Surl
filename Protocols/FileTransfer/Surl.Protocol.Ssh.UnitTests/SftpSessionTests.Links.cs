using System.Globalization;
using Surl.Content;
using static Surl.Protocol.Ssh.SftpTestPackets;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Protocol.Ssh;

/// <summary>
/// <c>SYMLINK</c>, <c>READLINK</c>, <c>LSTAT</c> and the other requests on the content store's peer
/// links (ADR-0242 decisions 3 to 7), each packet built by hand from draft-ietf-secsh-filexfer-02
/// with OpenSSH's <c>SYMLINK</c> order, target first, which is the order curl sends (ADR-0054).
/// </summary>
public sealed partial class SftpSessionTests
{
    private const uint LinkMode = 0xA1FF; // 0120777

    private static readonly ContentExposureOptions LinksOn = new() { AllowUploads = true, AllowPeerLinks = true, ListDirectories = true };

    [TestMethod]
    public async Task Symlink_InCurlsArgumentOrder_DownloadsTheTargetsBytesThroughTheLink()
    {
        var run = await RunAsync(LinkStore(), Symlink(1, "/a.txt", "/l.txt"), Open(2, "/l.txt"), Read(3, 0, 0, 100), Close(4, 0));

        CollectionAssert.AreEqual(Status(1, 0, "Success"), run.Replies[0]);
        CollectionAssert.AreEqual(DataReply(3, "hello world\n"), run.Replies[2]);
        CollectionAssert.Contains(run.Notes, "SFTP SYMLINK /l.txt -> OK");
        CollectionAssert.DoesNotContain(RootNames(), "l.txt");
    }

    [TestMethod]
    public async Task ReadLink_OfARelativeTarget_AnswersTheVirtualAbsoluteTarget()
    {
        var run = await RunAsync(LinkStore(), Symlink(1, "../a.txt", "/dir/l"), ReadLink(2, "/dir/l"));

        CollectionAssert.AreEqual(Framed(104, UInt32(2), UInt32(1), Text("/a.txt"), Text("/a.txt"), UInt32(0)), run.Replies[1]);
    }

    [TestMethod]
    public async Task LinkStat_IsTheLinkWhileStatAndFstatFollowIt()
    {
        var run = await RunAsync(
            LinkStore(),
            Symlink(1, "/a.txt", "/l.txt"),
            LinkStat(2, "/l.txt"),
            Stat(3, "/l.txt"),
            Open(4, "/l.txt"),
            Request(8, 5, Handle(0)),
            LinkStat(6, "/a.txt"),
            LinkStat(7, "/missing"));

        CollectionAssert.AreEqual(AttributesReply(2, 6, LinkMode, clock.GetUtcNow()), run.Replies[1]);
        CollectionAssert.AreEqual(AttributesReply(3, 12, RegularFile, WrittenAt), run.Replies[2]);
        CollectionAssert.AreEqual(AttributesReply(5, 12, RegularFile, WrittenAt), run.Replies[4]);
        CollectionAssert.AreEqual(AttributesReply(6, 12, RegularFile, WrittenAt), run.Replies[5]);
        CollectionAssert.AreEqual(Status(7, 2, "No such file"), run.Replies[6]);
    }

    [TestMethod]
    [DataRow("/nowhere", "/l", DisplayName = "dangling")]
    [DataRow("/l", "/l", DisplayName = "a loop")]
    public async Task Link_ThatLeadsNowhere_IsAbsentToStatAndALinkToLinkStat(string target, string link)
    {
        var run = await RunAsync(LinkStore(), Symlink(1, target, link), Stat(2, link), Open(3, link), LinkStat(4, link), ReadLink(5, link));

        CollectionAssert.AreEqual(Status(2, 2, "No such file"), run.Replies[1]);
        CollectionAssert.AreEqual(Status(3, 2, "No such file"), run.Replies[2]);
        CollectionAssert.AreEqual(AttributesReply(4, (ulong)target.Length, LinkMode, clock.GetUtcNow()), run.Replies[3]);
        CollectionAssert.AreEqual(Framed(104, UInt32(5), UInt32(1), Text(target), Text(target), UInt32(0)), run.Replies[4]);
    }

    [TestMethod]
    public async Task ReadDirectory_NamesEveryLinkDanglingOnesTooAsLinks()
    {
        var store = LinkStore();
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/dir/z", "/a.txt"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/dir/c", "/nowhere"));
        var now = clock.GetUtcNow();

        var run = await RunAsync(store, Request(11, 1, Text("/dir")), Request(12, 2, Handle(0)));

        var file = SftpReply.NameEntry(new ContentDirectoryEntry("b.txt", ContentEntryKind.File, 4, WrittenAt), now);
        CollectionAssert.AreEqual(Framed(104, UInt32(2), UInt32(3), file, LinkName("c", 8, now), LinkName("z", 6, now)), run.Replies[1]);
    }

    // A link's name in a READDIR answer: ls -l's "l" line and the link's own attributes.
    private static byte[] LinkName(string name, ulong size, DateTimeOffset made) =>
        Concat(
            Text(name),
            Text(string.Create(CultureInfo.InvariantCulture, $"lrwxrwxrwx 1 surl surl {size,12} {made:MMM} {made.Day,2} {made:HH:mm} {name}")),
            Attributes(size, LinkMode, made));

    [TestMethod]
    [DataRow(false, true, 8u, "Symbolic links cannot be created", "OP_UNSUPPORTED: peer links are off (--allow-peer-links)", DisplayName = "peer links off")]
    [DataRow(false, false, 8u, "Symbolic links cannot be created", "OP_UNSUPPORTED: peer links are off (--allow-peer-links)", DisplayName = "both off")]
    [DataRow(true, false, 3u, "Permission denied", "PERMISSION_DENIED: uploads are off (--allow-uploads)", DisplayName = "uploads off")]
    public async Task Symlink_WithoutItsOptions_IsRefusedAndNothingIsMade(bool allowPeerLinks, bool allowUploads, uint code, string message, string note)
    {
        var store = LinkStore(LinksOn with { AllowPeerLinks = allowPeerLinks, AllowUploads = allowUploads });

        var run = await RunAsync(store, Symlink(1, "/a.txt", "/l.txt"), ReadLink(2, "/l.txt"), LinkStat(3, "/l.txt"), ReadLink(4, "/a.txt"));

        CollectionAssert.AreEqual(Status(1, code, message), run.Replies[0]);
        CollectionAssert.AreEqual(Status(2, 2, "No such file"), run.Replies[1]);
        CollectionAssert.AreEqual(Status(3, 2, "No such file"), run.Replies[2]);
        CollectionAssert.AreEqual(Status(4, 4, "Not a symbolic link"), run.Replies[3]);
        CollectionAssert.Contains(run.Notes, "SFTP SYMLINK /l.txt -> " + note);
    }

    [TestMethod]
    public async Task Symlink_ThatDoesNotParse_IsBadMessageOnlyWithPeerLinksOn()
    {
        var off = await RunAsync(LinkStore(LinksOn with { AllowPeerLinks = false }), Request(20, 1, Text("/a.txt")));
        var on = await RunAsync(LinkStore(), Request(20, 1, Text("/a.txt")), Request(20, 2, Text("/a.txt"), Text("/l"), [0]));

        CollectionAssert.AreEqual(Status(1, 8, "Symbolic links cannot be created"), off.Replies[0]);
        CollectionAssert.AreEqual(Status(1, 5, "Bad message"), on.Replies[0]);
        CollectionAssert.AreEqual(Status(2, 5, "Bad message"), on.Replies[1]);
    }

    [TestMethod]
    [DataRow("/x", "/a.txt", 4u, "File already exists", DisplayName = "a file is there")]
    [DataRow("/x", "/dir", 4u, "File already exists", DisplayName = "a directory is there")]
    [DataRow("/x", "/", 4u, "File already exists", DisplayName = "the root")]
    [DataRow("/x", "/missing/l", 2u, "No such file", DisplayName = "no directory for the link")]
    [DataRow("/x", "/.surl/l", 3u, "Permission denied", DisplayName = "under /.surl")]
    [DataRow("/x", "/.l", 3u, "Permission denied", DisplayName = "a hidden link path")]
    [DataRow("/x", "/l/", 3u, "Permission denied", DisplayName = "a trailing slash")]
    [DataRow("/x", "/a\\b", 2u, "No such file", DisplayName = "a refused link path")]
    [DataRow("../x", "/l", 3u, "Permission denied", DisplayName = "a target above the root")]
    [DataRow("", "/l", 3u, "Permission denied", DisplayName = "an empty target")]
    [DataRow("/.surl/lock", "/l", 3u, "Permission denied", DisplayName = "a target under /.surl")]
    [DataRow("/.hidden.txt", "/l", 3u, "Permission denied", DisplayName = "a hidden target")]
    public async Task Symlink_Refused_MakesNothing(string target, string link, uint code, string message)
    {
        var store = LinkStore();

        var run = await RunAsync(store, Symlink(1, target, link), ReadLink(2, "/l"));

        CollectionAssert.AreEqual(Status(1, code, message), run.Replies[0]);
        CollectionAssert.AreEqual(Status(2, 2, "No such file"), run.Replies[1]);
    }

    [TestMethod]
    public async Task Symlink_WhereALinkIs_IsFileAlreadyExistsAndKeepsItsTarget()
    {
        var store = LinkStore();

        var run = await RunAsync(store, Symlink(1, "/a.txt", "/l"), Symlink(2, "/dir", "/l"));

        CollectionAssert.AreEqual(Status(2, 4, "File already exists"), run.Replies[1]);
        Assert.AreEqual("/a.txt", store.ReadLinkForTheTest("/l"));
    }

    [TestMethod]
    public async Task Symlink_PastTheCountLimit_IsTooManyLinks()
    {
        var store = LinkStore();
        for (var made = 0; made < ContentStore.MaxPeerLinks; made++)
        {
            store.CreateLinkForTheTest($"/l{made}", "/a.txt");
        }

        var run = await RunAsync(store, Symlink(1, "/a.txt", "/last"));

        CollectionAssert.AreEqual(Status(1, 4, "Too many links"), run.Replies[0]);
        CollectionAssert.Contains(run.Notes, "SFTP SYMLINK /last -> FAILURE: too many links");
    }

    [TestMethod]
    [DataRow("/a.txt", DisplayName = "a link to a file")]
    [DataRow("/dir", DisplayName = "a link to a directory")]
    [DataRow("/nowhere", DisplayName = "a dangling link")]
    public async Task Remove_OfALink_RemovesTheLinkAndNeverTheTarget(string target)
    {
        var store = LinkStore();

        var run = await RunAsync(store, Symlink(1, target, "/l"), Request(13, 2, Text("/l")), LinkStat(3, "/l"));

        CollectionAssert.AreEqual(Status(2, 0, "Success"), run.Replies[1]);
        CollectionAssert.AreEqual(Status(3, 2, "No such file"), run.Replies[2]);
        Assert.AreEqual("hello world\n", TextOf("a.txt"));
        Assert.AreEqual("bee\n", TextOf("dir", "b.txt"));
    }

    [TestMethod]
    public async Task Rename_OfALink_MovesTheLinkAndALinkAtTheDestinationIsInTheWay()
    {
        var store = LinkStore();

        var run = await RunAsync(
            store,
            Symlink(1, "/nowhere", "/l"),
            Request(18, 2, Text("/l"), Text("/m")),
            Request(18, 3, Text("/a.txt"), Text("/m")));

        CollectionAssert.AreEqual(Status(2, 0, "Success"), run.Replies[1]);
        CollectionAssert.AreEqual(Status(3, 4, "File already exists"), run.Replies[2]);
        Assert.IsNull(store.ReadLinkForTheTest("/l"));
        Assert.AreEqual("/nowhere", store.ReadLinkForTheTest("/m"));
    }

    [TestMethod]
    [DataRow("/a.txt", DisplayName = "a link to a file")]
    [DataRow("/dir", DisplayName = "a link to a directory")]
    [DataRow("/nowhere", DisplayName = "a dangling link")]
    public async Task MakeAndRemoveDirectory_OnALink_AreRefused(string target)
    {
        var run = await RunAsync(LinkStore(), Symlink(1, target, "/l"), Request(14, 2, Text("/l"), UInt32(0)), Request(15, 3, Text("/l")));

        CollectionAssert.AreEqual(Status(2, 4, "File already exists"), run.Replies[1]);
        CollectionAssert.AreEqual(Status(3, 4, "Not a directory"), run.Replies[2]);
    }

    [TestMethod]
    public async Task Open_ForWritingThroughALink_WritesTheTargetAndExclusiveRefusesTheLink()
    {
        var store = LinkStore();

        var run = await RunAsync(
            store,
            Symlink(1, "/new.txt", "/l"),
            Open(2, "/l", 0x2A), // WRITE|CREAT|EXCL
            Open(3, "/l", CurlUpload),
            Write(4, 0, 0, "made"),
            Close(5, 0));

        CollectionAssert.AreEqual(Status(2, 4, "File already exists"), run.Replies[1]);
        CollectionAssert.AreEqual(Status(5, 0, "Success"), run.Replies[4]);
        Assert.AreEqual("made", TextOf("new.txt"));
        Assert.AreEqual("/new.txt", store.ReadLinkForTheTest("/l"));
    }

    [TestMethod]
    public async Task Links_WithUploadsOff_AreFollowedButNeitherRemovedNorRenamed()
    {
        var store = LinkStore(LinksOn with { AllowUploads = false });
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/l", "/a.txt"));

        var run = await RunAsync(store, Request(13, 1, Text("/l")), Request(18, 2, Text("/l"), Text("/m")), Stat(3, "/l"));

        CollectionAssert.AreEqual(Status(1, 3, "Permission denied"), run.Replies[0]);
        CollectionAssert.AreEqual(Status(2, 3, "Permission denied"), run.Replies[1]);
        CollectionAssert.AreEqual(AttributesReply(3, 12, RegularFile, WrittenAt), run.Replies[2]);
        Assert.AreEqual("/a.txt", store.ReadLinkForTheTest("/l"));
    }

    private ContentStore LinkStore(ContentExposureOptions? options = null) =>
        new(InMemoryContentFileSystem.RootPath, StandardFiles(), options ?? LinksOn) { LinkClock = clock };

    private static byte[] Symlink(uint id, string target, string link) => Request(20, id, Text(target), Text(link));

    private static byte[] ReadLink(uint id, string path) => Request(19, id, Text(path));

    private static byte[] LinkStat(uint id, string path) => Request(7, id, Text(path));

    private static byte[] Stat(uint id, string path) => Request(17, id, Text(path));
}
