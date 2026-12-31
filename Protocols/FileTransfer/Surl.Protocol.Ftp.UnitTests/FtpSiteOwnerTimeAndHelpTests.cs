using System.Globalization;
using Surl.Content;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;
using static Surl.Protocol.Ftp.FtpUploadTests;

namespace Surl.Protocol.Ftp;

/// <summary>
/// <c>SITE CHOWN</c>, <c>CHGRP</c>, <c>UTIME</c> and <c>HELP</c> with <c>--allow-uploads</c>
/// (ADR-0241 decision 5): owners and times are the content store's own record.
/// </summary>
[TestClass]
public sealed class FtpSiteOwnerTimeAndHelpTests
{
    private const string ChownSucceeded = "200 SITE CHOWN command successful\r\n";
    private const string ChgrpSucceeded = "200 SITE CHGRP command successful\r\n";
    private const string UtimeSucceeded = "200 SITE UTIME command successful\r\n";
    private const string SyntaxError = "501 Syntax error in arguments\r\n";
    private const string NoSuchFile = "550 No such file\r\n";
    private const string NotPermitted = "550 Not permitted\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("SITE CHOWN 1000 a.txt", "/a.txt", 1000u, 0u, DisplayName = "An owner alone")]
    [DataRow("SITE CHOWN 1000:2000 a.txt", "/a.txt", 1000u, 2000u, DisplayName = "An owner and a group")]
    [DataRow("site chown 4294967295:4294967295 /a.txt", "/a.txt", 4294967295u, 4294967295u, DisplayName = "The largest IDs, any case")]
    [DataRow("SITE CHOWN 7 dir", "/dir", 7u, 0u, DisplayName = "A directory")]
    public async Task SiteChown_Entry_StoresTheIdsAndPublishesOwnerChanged(string command, string path, uint owner, uint group)
    {
        var events = new RecordingSurlEventPublisher();
        var store = Store(StandardFileSystem(), events);

        var written = await ServeAsync(command + "\r\n", store);

        Assert.AreEqual(ChownSucceeded, written);
        AssertOwners(store, path, owner, group);
        var change = events.Events.OfType<StoreChangedEvent>().Single();
        Assert.AreEqual(StoreChange.OwnerChanged, change.Change);
        Assert.AreEqual(path, change.Name);
        Assert.AreEqual(1L, change.ExchangeId);
    }

    [TestMethod]
    public async Task SiteChgrp_ThenChown_EachKeepsTheIdItDoesNotName()
    {
        var events = new RecordingSurlEventPublisher();
        var store = Store(StandardFileSystem(), events);

        var written = await ServeAsync("SITE CHGRP 20 a.txt\r\nSITE CHOWN 10 a.txt\r\n", store);

        Assert.AreEqual(ChgrpSucceeded + ChownSucceeded, written);
        AssertOwners(store, "/a.txt", 10, 20);
        Assert.HasCount(2, events.Events.OfType<StoreChangedEvent>().ToList());
    }

    [TestMethod]
    public async Task SiteChown_TheIdsAlreadyThere_Answers200AndPublishesNothing()
    {
        var events = new RecordingSurlEventPublisher();

        var written = await ServeAsync("SITE CHOWN 0:0 a.txt\r\n", Store(StandardFileSystem(), events));

        Assert.AreEqual(ChownSucceeded, written);
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    [DataRow("202601020304", "2026-01-02T03:04:00", DisplayName = "Minutes")]
    [DataRow("20260102030405", "2026-01-02T03:04:05", DisplayName = "Seconds")]
    [DataRow("197001010000", "1970-01-01T00:00:00", DisplayName = "The first accepted time")]
    public async Task SiteUtime_Entry_SetsItsLastWriteTimeInUtc(string time, string expected)
    {
        var fileSystem = StandardFileSystem();

        var written = await ServeAsync($"SITE UTIME {time} a.txt\r\n", Store(fileSystem));

        Assert.AreEqual(UtimeSucceeded, written);
        Assert.AreEqual(
            DateTimeOffset.Parse(expected, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
            fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "a.txt")));
    }

    [TestMethod]
    public async Task SiteHelp_WithUploadsAllowed_ListsTheWords()
    {
        var written = await ServeAsync("SITE HELP\r\nsite help chmod\r\n", Store(StandardFileSystem()));

        Assert.AreEqual("200 CHMOD CHGRP CHOWN HELP UTIME\r\n200 CHMOD CHGRP CHOWN HELP UTIME\r\n", written);
    }

    [TestMethod]
    [DataRow("SITE CHOWN", DisplayName = "CHOWN: nothing")]
    [DataRow("SITE CHOWN 1000", DisplayName = "CHOWN: no path")]
    [DataRow("SITE CHOWN 1000 ", DisplayName = "CHOWN: an empty path")]
    [DataRow("SITE CHOWN bob a.txt", DisplayName = "CHOWN: a name")]
    [DataRow("SITE CHOWN -1 a.txt", DisplayName = "CHOWN: a sign")]
    [DataRow("SITE CHOWN 4294967296 a.txt", DisplayName = "CHOWN: past 32 bits")]
    [DataRow("SITE CHOWN :5 a.txt", DisplayName = "CHOWN: no owner")]
    [DataRow("SITE CHOWN 5: a.txt", DisplayName = "CHOWN: an empty group")]
    [DataRow("SITE CHOWN 5:x a.txt", DisplayName = "CHOWN: a group that is a name")]
    [DataRow("SITE CHGRP", DisplayName = "CHGRP: nothing")]
    [DataRow("SITE CHGRP 5", DisplayName = "CHGRP: no path")]
    [DataRow("SITE CHGRP x a.txt", DisplayName = "CHGRP: a name")]
    [DataRow("SITE CHGRP 5:6 a.txt", DisplayName = "CHGRP: two IDs")]
    [DataRow("SITE UTIME", DisplayName = "UTIME: nothing")]
    [DataRow("SITE UTIME 202601020304", DisplayName = "UTIME: no path")]
    [DataRow("SITE UTIME 20260102 a.txt", DisplayName = "UTIME: a date alone")]
    [DataRow("SITE UTIME 2026010203040 a.txt", DisplayName = "UTIME: thirteen digits")]
    [DataRow("SITE UTIME 202613020304 a.txt", DisplayName = "UTIME: month 13")]
    [DataRow("SITE UTIME 196912312359 a.txt", DisplayName = "UTIME: before 1970")]
    public async Task Site_BadArguments_Answers501AndChangesNothing(string command)
    {
        var events = new RecordingSurlEventPublisher();
        var fileSystem = StandardFileSystem();
        var before = fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "a.txt"));

        var written = await ServeAsync(command + "\r\n", Store(fileSystem, events));

        Assert.AreEqual(SyntaxError, written);
        Assert.AreEqual(before, fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "a.txt")));
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    [DataRow("SITE CHOWN 1 missing.txt", DisplayName = "CHOWN: a missing file")]
    [DataRow("SITE CHOWN 1 .secret.txt", DisplayName = "CHOWN: a hidden file")]
    [DataRow("SITE CHOWN 1 ../a.txt", DisplayName = "CHOWN: above the root")]
    [DataRow("SITE CHGRP 1 /.surl/state.txt", DisplayName = "CHGRP: under the service-state folder")]
    [DataRow("SITE CHGRP 1 missing.txt", DisplayName = "CHGRP: a missing file")]
    [DataRow("SITE UTIME 202601020304 missing.txt", DisplayName = "UTIME: a missing file")]
    [DataRow("SITE UTIME 202601020304 .secret.txt", DisplayName = "UTIME: a hidden file")]
    public async Task Site_NothingThere_Answers550NoSuchFile(string command)
    {
        var events = new RecordingSurlEventPublisher();

        var written = await ServeAsync(command + "\r\n", Store(StandardFileSystem(), events));

        Assert.AreEqual(NoSuchFile, written);
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    [DataRow("SITE CHOWN 1 team/notes.txt", DisplayName = "CHOWN")]
    [DataRow("SITE CHGRP 1 team/notes.txt", DisplayName = "CHGRP")]
    [DataRow("SITE UTIME 202601020304 team/notes.txt", DisplayName = "UTIME")]
    public async Task Site_InAReadOnlyShare_Answers550NotPermittedAndChangesNothing(string command)
    {
        var sharePath = Path.Join(InMemoryContentFileSystem.RootPath, "shared-folder");
        var share = new InMemoryContentFileSystem(TimeProvider.System);
        share.CreateDirectory(sharePath);
        var notes = Path.Join(sharePath, "notes.txt");
        using (var file = share.CreateFileForAsyncWrite(notes))
        {
            file.Write("shared\n"u8);
        }

        var before = share.GetLastWriteTimeUtc(notes);
        var events = new RecordingSurlEventPublisher();
        var store = new ContentStore(
            InMemoryContentFileSystem.RootPath,
            StandardFileSystem(),
            new ContentExposureOptions { AllowUploads = true },
            [new ContentShare("team", sharePath, share) { IsReadOnly = true }],
            [],
            events);

        var written = await ServeAsync(command + "\r\n", store);

        Assert.AreEqual(NotPermitted, written);
        Assert.AreEqual(before, share.GetLastWriteTimeUtc(notes));
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    [DataRow("SITE CHOWN 1000 a.txt", DisplayName = "CHOWN")]
    [DataRow("SITE CHGRP 1000 a.txt", DisplayName = "CHGRP")]
    [DataRow("SITE UTIME 202601020304 a.txt", DisplayName = "UTIME")]
    [DataRow("SITE HELP", DisplayName = "HELP")]
    public async Task Site_WithoutAllowUploads_Answers550AndChangesNothing(string command)
    {
        var events = new RecordingSurlEventPublisher();
        var fileSystem = StandardFileSystem();
        var before = fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "a.txt"));
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions(), [], [], events);

        var written = await ServeAsync(command + "\r\n", store);

        Assert.AreEqual(NotPermitted, written);
        Assert.AreEqual(before, fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "a.txt")));
        AssertOwners(store, "/a.txt", 0, 0);
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    private static void AssertOwners(ContentStore store, string path, uint owner, uint group)
    {
        var status = store.GetEntryStatus(store.MapRequestPath(path))!;
        Assert.AreEqual(owner, status.OwnerId);
        Assert.AreEqual(group, status.GroupId);
    }

    private Task<string> ServeAsync(string commands, ContentStore store) =>
        ServeLoggedInAsync(commands, TestContext.CancellationToken, contentStore: store);

    private static ContentStore Store(InMemoryContentFileSystem fileSystem, ISurlEventPublisher? events = null) =>
        new(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { AllowUploads = true }, [], [], events);
}
