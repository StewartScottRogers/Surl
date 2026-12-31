using System.Net;
using Surl.Content;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;
using static Surl.Protocol.Ftp.FtpUploadTests;

namespace Surl.Protocol.Ftp;

/// <summary>
/// <c>SITE CHMOD &lt;mode&gt; &lt;path&gt;</c>: a mode without the owner write bit marks the file
/// read-only in the content store, and no mode ever lifts the mark (ADR-0241 decision 4).
/// </summary>
[TestClass]
public sealed class FtpSiteChmodTests
{
    private const string Succeeded = "200 SITE CHMOD command successful\r\n";
    private const string SyntaxError = "501 Syntax error in arguments\r\n";
    private const string NoSuchFile = "550 No such file\r\n";
    private const string NotPermitted = "550 Not permitted\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("SITE CHMOD 644 a.txt", DisplayName = "644 on a file")]
    [DataRow("SITE CHMOD 0755 a.txt", DisplayName = "Four digits")]
    [DataRow("SITE CHMOD 200 a.txt", DisplayName = "The owner write bit alone")]
    [DataRow("SITE CHMOD 4600 /a.txt", DisplayName = "A special bit and an absolute path")]
    [DataRow("site chmod 644 a.txt", DisplayName = "The words in any case")]
    [DataRow("SITE CHMOD 755 dir", DisplayName = "A directory")]
    public async Task SiteChmod_ModeKeepingTheOwnerWriteBit_Answers200AndChangesNothing(string command)
    {
        var fileSystem = StandardFileSystem();
        var events = new RecordingSurlEventPublisher();

        var written = await ServeAsync(command + "\r\n", Store(fileSystem, events));

        Assert.AreEqual(Succeeded, written);
        Assert.IsFalse(IsReadOnly(fileSystem, "a.txt"));
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    [DataRow("444", DisplayName = "444")]
    [DataRow("0400", DisplayName = "Four digits")]
    [DataRow("0", DisplayName = "One digit")]
    [DataRow("077", DisplayName = "Group and other bits alone")]
    [DataRow("1577", DisplayName = "Every bit but the owner's write")]
    public async Task SiteChmod_ModeWithoutTheOwnerWriteBit_MarksTheFileReadOnly(string mode)
    {
        var fileSystem = StandardFileSystem();
        var events = new RecordingSurlEventPublisher();

        var written = await ServeAsync($"SITE CHMOD {mode} a.txt\r\n", Store(fileSystem, events));

        Assert.AreEqual(Succeeded, written);
        Assert.IsTrue(IsReadOnly(fileSystem, "a.txt"));
        var change = events.Events.OfType<StoreChangedEvent>().Single();
        Assert.AreEqual(StoreChange.MadeReadOnly, change.Change);
        Assert.AreEqual("/a.txt", change.Name);
        Assert.AreEqual(1L, change.ExchangeId);
    }

    [TestMethod]
    public async Task SiteChmod_ThenStor_TheUploadIsRefused()
    {
        var fileSystem = StandardFileSystem();
        var dataConnections = new InMemoryDataConnections().ScriptPassiveListener(
            new IPEndPoint(IPAddress.Loopback, 50100), new InMemoryConnection(Ascii("replaced\n")));

        var written = await ServeLoggedInAsync(
            "SITE CHMOD 444 a.txt\r\nEPSV\r\nSTOR a.txt\r\n", TestContext.CancellationToken, dataConnections, contentStore: Store(fileSystem));

        Assert.AreEqual(Succeeded + "229 Entering Extended Passive Mode (|||50100|)\r\n" + NotPermitted, written);
        Assert.AreEqual(FileText, ReadFile(fileSystem, "a.txt"));
    }

    [TestMethod]
    public async Task SiteChmod_OnAReadOnlyFile_NeverLiftsTheMarkAndPublishesNothingMore()
    {
        var fileSystem = StandardFileSystem();
        var events = new RecordingSurlEventPublisher();

        var written = await ServeAsync("SITE CHMOD 444 a.txt\r\nSITE CHMOD 400 a.txt\r\nSITE CHMOD 644 a.txt\r\n", Store(fileSystem, events));

        Assert.AreEqual(Succeeded + Succeeded + Succeeded, written);
        Assert.IsTrue(IsReadOnly(fileSystem, "a.txt"));
        Assert.HasCount(1, events.Events.OfType<StoreChangedEvent>().ToList());
    }

    [TestMethod]
    public async Task SiteChmod_PathWithSpacesUnderTheCurrentDirectory_MarksThatFile()
    {
        var fileSystem = StandardFileSystem();
        using (var file = fileSystem.CreateFileForAsyncWrite(Path.Join(InMemoryContentFileSystem.RootPath, "dir", "my file")))
        {
            file.Write("x"u8);
        }

        var written = await ServeAsync("CWD dir\r\nSITE CHMOD 444 my file\r\n", Store(fileSystem));

        Assert.AreEqual("250 Directory changed\r\n" + Succeeded, written);
        Assert.IsTrue(IsReadOnly(fileSystem, "dir", "my file"));
    }

    [TestMethod]
    [DataRow("SITE CHMOD", DisplayName = "No mode")]
    [DataRow("SITE CHMOD ", DisplayName = "Nothing after the word")]
    [DataRow("SITE CHMOD 644", DisplayName = "No path")]
    [DataRow("SITE CHMOD 644 ", DisplayName = "An empty path")]
    [DataRow("SITE CHMOD  444 a.txt", DisplayName = "Two spaces before the mode")]
    [DataRow("SITE CHMOD 00444 a.txt", DisplayName = "Five digits")]
    [DataRow("SITE CHMOD 448 a.txt", DisplayName = "A digit that is not octal")]
    [DataRow("SITE CHMOD -44 a.txt", DisplayName = "A sign")]
    [DataRow("SITE CHMOD u-w a.txt", DisplayName = "A symbolic mode")]
    public async Task SiteChmod_BadArguments_Answers501(string command)
    {
        var fileSystem = StandardFileSystem();

        var written = await ServeAsync(command + "\r\n", Store(fileSystem));

        Assert.AreEqual(SyntaxError, written);
        Assert.IsFalse(IsReadOnly(fileSystem, "a.txt"));
    }

    [TestMethod]
    [DataRow("SITE CHMOD 444 missing.txt", DisplayName = "A missing file")]
    [DataRow("SITE CHMOD 644 missing.txt", DisplayName = "A missing file, writable mode")]
    [DataRow("SITE CHMOD 444 .secret.txt", DisplayName = "A hidden file")]
    [DataRow("SITE CHMOD 644 .secret.txt", DisplayName = "A hidden file, writable mode")]
    [DataRow("SITE CHMOD 444 /.surl/state.txt", DisplayName = "Under the service-state folder")]
    [DataRow("SITE CHMOD 444 ../a.txt", DisplayName = "Above the root")]
    [DataRow("SITE CHMOD 444 dir", DisplayName = "A directory is never read-only")]
    public async Task SiteChmod_NoFileThere_Answers550NoSuchFile(string command)
    {
        var fileSystem = StandardFileSystem();
        var events = new RecordingSurlEventPublisher();

        var written = await ServeAsync(command + "\r\n", Store(fileSystem, events));

        Assert.AreEqual(NoSuchFile, written);
        Assert.IsFalse(IsReadOnly(fileSystem, ".secret.txt"));
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    [DataRow("SITE CHMOD 444 team/notes.txt", NotPermitted, DisplayName = "Marking is not permitted")]
    [DataRow("SITE CHMOD 644 team/notes.txt", Succeeded, DisplayName = "A writable mode changes nothing")]
    [DataRow("SITE CHMOD 444 team/missing.txt", NoSuchFile, DisplayName = "A missing file")]
    public async Task SiteChmod_InAReadOnlyShare_MarksNothing(string command, string reply)
    {
        var sharePath = Path.Join(InMemoryContentFileSystem.RootPath, "shared-folder");
        var share = new InMemoryContentFileSystem(TimeProvider.System);
        share.CreateDirectory(sharePath);
        var notes = Path.Join(sharePath, "notes.txt");
        using (var file = share.CreateFileForAsyncWrite(notes))
        {
            file.Write("shared\n"u8);
        }

        var store = new ContentStore(
            InMemoryContentFileSystem.RootPath,
            StandardFileSystem(),
            new ContentExposureOptions { AllowUploads = true },
            [new ContentShare("team", sharePath, share) { IsReadOnly = true }],
            []);

        var written = await ServeAsync(command + "\r\n", store);

        Assert.AreEqual(reply, written);
        Assert.IsFalse(share.IsReadOnlyFile(notes));
    }

    [TestMethod]
    public async Task SiteChmod_WithoutAllowUploads_Answers550AndMarksNothing()
    {
        var fileSystem = StandardFileSystem();

        var written = await ServeAsync("SITE CHMOD 444 a.txt\r\n", FtpUploadTests.Store(fileSystem, allowUploads: false));

        Assert.AreEqual(NotPermitted, written);
        Assert.IsFalse(IsReadOnly(fileSystem, "a.txt"));
    }

    private Task<string> ServeAsync(string commands, ContentStore store) =>
        ServeLoggedInAsync(commands, TestContext.CancellationToken, contentStore: store);

    private static ContentStore Store(InMemoryContentFileSystem fileSystem, ISurlEventPublisher? events = null) =>
        new(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { AllowUploads = true }, [], [], events);

    private static bool IsReadOnly(InMemoryContentFileSystem fileSystem, params string[] segments) =>
        fileSystem.IsReadOnlyFile(Path.Join([InMemoryContentFileSystem.RootPath, .. segments]));
}
