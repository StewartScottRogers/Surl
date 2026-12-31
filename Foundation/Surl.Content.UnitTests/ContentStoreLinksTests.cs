using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Content;

[TestClass]
public sealed class ContentStoreLinksTests
{
    private static readonly string Root = Path.Join("/", "srv", "linked");

    private static readonly string TeamRoot = Path.Join("/", "srv", "linkedteam");

    private static readonly DateTimeOffset Made = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static readonly ContentExposureOptions LinksOn = new()
    {
        AllowPeerLinks = true,
        AllowUploads = true,
        ListDirectories = true,
    };

    private readonly RecordingSurlEventPublisher events = new();

    private readonly InMemoryContentFileSystem fileSystem = new(TimeProvider.System);

    private readonly InMemoryContentFileSystem teamFileSystem = new(TimeProvider.System);

    private static CancellationToken None => CancellationToken.None;

    [TestMethod]
    public void AllowPeerLinks_ByDefault_IsOff()
    {
        Assert.IsFalse(new ContentExposureOptions().AllowPeerLinks);
        Assert.IsFalse(ContentExposureOptions.ServeEverythingInsideTheRoot.AllowPeerLinks);
        Assert.AreSame(TimeProvider.System, new ContentStore(Root, fileSystem, LinksOn).LinkClock);
    }

    [TestMethod]
    public async Task CreateLink_ToAFile_IsReadBackMappedToTheTargetAndPublished()
    {
        ContentStore store = await StoreAsync();
        ContentCaller caller = Caller().WithExchange(9);

        ContentLinkResult result = Link(store, "/l", "/a.txt", caller);

        Assert.AreEqual(ContentLinkResult.Created, result);
        Assert.AreEqual("/a.txt", store.ReadPeerLinkTarget(Map(store, "/l")));
        Assert.AreEqual(fileSystem.ResolveFinalPath(Path.Join(Root, "a.txt")), Map(store, "/l").Location);
        Assert.AreEqual(ContentEntryKind.File, Map(store, "/l").EntryKind);
        Assert.AreEqual(3L, store.GetFileStatus(Map(store, "/l"))!.Length);
        CollectionAssert.AreEqual(
            new SurlEvent[] { new StoreChangedEvent(StoreKind.Content, StoreChange.LinkCreated, "/l", null, 9) },
            events.Events.ToArray());
        Assert.IsFalse(fileSystem.EnumerateDirectoryEntryNames(Root).Contains("l"));
    }

    [TestMethod]
    [DataRow("/dir/l", "b.txt", "/dir/b.txt")]
    [DataRow("/dir/l", "./../a.txt", "/a.txt")]
    [DataRow("/dir/l", "//dir//b.txt/", "/dir/b.txt")]
    [DataRow("/l", "/dir/nothing/../b.txt", "/dir/b.txt")]
    [DataRow("/l", "/", "/")]
    public async Task CreateLink_ATarget_IsKeptResolvedAndAbsolute(string link, string target, string kept)
    {
        ContentStore store = await StoreAsync();

        Assert.AreEqual(ContentLinkResult.Created, Link(store, link, target));

        Assert.AreEqual(kept, store.ReadPeerLinkTarget(Map(store, link)));
    }

    [TestMethod]
    public async Task CreateLink_ARelativeTargetUnderALinkedDirectory_IsReadFromTheRealDirectory()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/d", "/dir");

        Link(store, "/d/l", "b.txt");

        Assert.AreEqual("/dir/b.txt", store.ReadPeerLinkTarget(Map(store, "/dir/l")));
        Assert.AreEqual(fileSystem.ResolveFinalPath(Path.Join(Root, "dir", "b.txt")), Map(store, "/d/l").Location);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("..")]
    [DataRow("/../a.txt")]
    [DataRow("/dir/../../a.txt")]
    [DataRow("a\\b")]
    [DataRow("c:/a")]
    [DataRow("a\u0001b")]
    [DataRow("a.")]
    [DataRow("a ")]
    [DataRow("CON")]
    [DataRow("/.surl/lock")]
    [DataRow("/.SURL")]
    [DataRow("/.hidden")]
    [DataRow("/dir/.hidden/x")]
    public async Task CreateLink_ARefusedTarget_MakesNothing(string target)
    {
        ContentStore store = await StoreAsync();

        Assert.AreEqual(ContentLinkResult.RefusedTarget, Link(store, "/l", target));

        Assert.AreEqual(ContentEntryKind.None, Map(store, "/l").EntryKind);
        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/l")));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task CreateLink_ATargetThatIsNotUtf8OrIsTooLong_IsRefused()
    {
        ContentStore store = await StoreAsync();

        Assert.AreEqual(ContentLinkResult.RefusedTarget, store.CreateLink(Map(store, "/l"), [0xff, 0xfe]));
        Assert.AreEqual(ContentLinkResult.RefusedTarget, Link(store, "/l", "/" + new string('a', 4096)));
        Assert.AreEqual(ContentLinkResult.Created, Link(store, "/l", "/" + new string('a', 4095)));
    }

    [TestMethod]
    public async Task CreateLink_ADotTargetWithDotFilesServed_IsKept()
    {
        ContentStore store = await StoreAsync(LinksOn with { ServeDotFiles = true });

        Assert.AreEqual(ContentLinkResult.Created, Link(store, "/l", "/.hidden"));
    }

    [TestMethod]
    public async Task CreateLink_WithTheSwitchOff_IsLinksOffWhateverElseIsSet()
    {
        ContentStore store = await StoreAsync(new ContentExposureOptions { AllowUploads = true });

        Assert.AreEqual(ContentLinkResult.LinksOff, Link(store, "/l", "/a.txt"));
        Assert.AreEqual(ContentLinkResult.LinksOff, store.CreateLinkForTheTest("/l", "/a.txt"));

        Assert.AreEqual(ContentEntryKind.None, Map(store, "/l").EntryKind);
        Assert.IsNull(store.ReadLinkForTheTest("/l"));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task CreateLink_WithUploadsOff_IsNotPermittedButTheTestMayMakeOne()
    {
        ContentStore store = await StoreAsync(new ContentExposureOptions { AllowPeerLinks = true });

        Assert.AreEqual(ContentLinkResult.NotPermitted, Link(store, "/l", "/a.txt"));
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/l", "/a.txt"));

        Assert.AreEqual("/a.txt", store.ReadLinkForTheTest("/l"));
        Assert.AreEqual(ContentEntryKind.File, Map(store, "/l").EntryKind);
        CollectionAssert.AreEqual(
            new SurlEvent[] { new StoreChangedEvent(StoreKind.Content, StoreChange.LinkCreated, "/l", null, null) },
            events.Events.ToArray());
    }

    [TestMethod]
    [DataRow("/missing/l", ContentLinkResult.NoSuchDirectory)]
    [DataRow("/a.txt/l", ContentLinkResult.NoSuchDirectory)]
    [DataRow("/../l", ContentLinkResult.NoSuchDirectory)]
    [DataRow("/.hidden", ContentLinkResult.NotPermitted)]
    [DataRow("/.surl/l", ContentLinkResult.NotPermitted)]
    [DataRow("/l/", ContentLinkResult.NotPermitted)]
    [DataRow("/a.txt", ContentLinkResult.Exists)]
    [DataRow("/dir", ContentLinkResult.Exists)]
    [DataRow("/", ContentLinkResult.Exists)]
    public async Task CreateLink_ALinkPathThatCannotTakeOne_SaysWhy(string link, ContentLinkResult expected)
    {
        ContentStore store = await StoreAsync();

        Assert.AreEqual(expected, Link(store, link, "/a.txt"));
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task CreateLink_WhereALinkIs_Exists()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/missing");

        Assert.AreEqual(ContentLinkResult.Exists, Link(store, "/l", "/a.txt"));
        Assert.AreEqual(ContentLinkResult.Exists, store.CreateLinkForTheTest("/l", "/a.txt"));
    }

    [TestMethod]
    public async Task CreateLink_PastTheCountLimit_IsTooManyLinks()
    {
        ContentStore store = await StoreAsync();
        for (int index = 0; index < ContentStore.MaxPeerLinks; index++)
        {
            Assert.AreEqual(ContentLinkResult.Created, Link(store, $"/l{index}", "/a.txt"));
        }

        Assert.AreEqual(ContentLinkResult.TooManyLinks, Link(store, "/more", "/a.txt"));
        Assert.AreEqual(10_000, ContentStore.MaxPeerLinks);
    }

    [TestMethod]
    public async Task Map_EightLinksInARow_ReachTheTargetAndANinthIsHidden()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l1", "/a.txt");
        for (int index = 2; index <= 9; index++)
        {
            Link(store, $"/l{index}", $"/l{index - 1}");
        }

        Assert.AreEqual(ContentEntryKind.File, Map(store, "/l8").EntryKind);
        ContentPathMapping ninth = Map(store, "/l9");
        Assert.AreEqual(ContentEntryKind.None, ninth.EntryKind);
        Assert.AreEqual(ContentUploadResult.NotPermitted, await WriteAsync(store, "/l9", "xy"));
    }

    [TestMethod]
    [DataRow("/loop")]
    [DataRow("/loop/x")]
    public async Task Map_ALoop_IsAbsentAndNotWritableAndTheLinkIsStillRemovable(string path)
    {
        ContentStore store = await StoreAsync();
        Link(store, "/loop", "/loop");

        Assert.AreEqual(ContentEntryKind.None, Map(store, path).EntryKind);
        Assert.AreEqual(ContentUploadResult.NotPermitted, await WriteAsync(store, path, "xy"));
        Assert.AreEqual(ContentChangeResult.Done, store.DeleteFile(Map(store, "/loop")));
        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/loop")));
    }

    [TestMethod]
    public async Task Map_ALinkToADirectory_IsFollowedInTheMiddleOfAPath()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/d", "/dir");

        Assert.AreEqual(fileSystem.ResolveFinalPath(Path.Join(Root, "dir", "b.txt")), Map(store, "/d/b.txt").Location);
        Assert.AreEqual(ContentEntryKind.Directory, Map(store, "/d/").EntryKind);
    }

    [TestMethod]
    public async Task Map_ADanglingLink_IsMissingAndAWriteCreatesTheTarget()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/dir/new.txt");

        Assert.AreEqual(ContentEntryKind.None, Map(store, "/l").EntryKind);
        Assert.AreEqual(ContentUploadResult.Written, await WriteAsync(store, "/l", "xy"));

        Assert.AreEqual(2L, fileSystem.GetFileLength(Path.Join(Root, "dir", "new.txt")));
        Assert.AreEqual("/dir/new.txt", store.ReadPeerLinkTarget(Map(store, "/l")));
        Assert.AreEqual(
            new StoreChangedEvent(StoreKind.Content, StoreChange.Written, "/dir/new.txt", 2, null),
            events.Events[^1]);
    }

    [TestMethod]
    public async Task Map_ALinkWhereARealFileIs_IsIgnored()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/a.txt");
        await CreateFileAsync(fileSystem, Path.Join(Root, "l"), "real!");

        Assert.AreEqual(fileSystem.ResolveFinalPath(Path.Join(Root, "l")), Map(store, "/l").Location);
        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/l")));
    }

    [TestMethod]
    public async Task Map_ATargetTheCallerMayNotReadOrWrite_IsAnsweredAsAskedForDirectly()
    {
        ContentStore store = await StoreWithShareAsync(new Dictionary<string, ContentShareAccess>(StringComparer.Ordinal) { ["ann"] = ContentShareAccess.ReadWrite, ["bob"] = ContentShareAccess.Read });
        Link(store, "/l", "/team/t.txt", ContentCaller.ForAccount("ann", "sftp"));

        Assert.AreEqual(ContentEntryKind.None, Map(store, "/l").EntryKind);
        Assert.AreEqual(ContentEntryKind.File, Map(store, "/l", ContentCaller.ForAccount("bob", "sftp")).EntryKind);
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.SetOwner(Map(store, "/l", ContentCaller.ForAccount("bob", "sftp")), 1, 1));
        Assert.AreEqual("/team/t.txt", store.ReadPeerLinkTarget(Map(store, "/l")));
    }

    [TestMethod]
    public async Task CreateLink_InAShareReadOnlyToTheCaller_IsNotPermittedAndNeitherIsChangingOne()
    {
        ContentStore store = await StoreWithShareAsync(new Dictionary<string, ContentShareAccess>(StringComparer.Ordinal) { ["ann"] = ContentShareAccess.ReadWrite, ["bob"] = ContentShareAccess.Read });
        ContentCaller ann = ContentCaller.ForAccount("ann", "sftp");
        ContentCaller bob = ContentCaller.ForAccount("bob", "sftp");
        Link(store, "/team/l", "/a.txt", ann);

        Assert.AreEqual(ContentLinkResult.NotPermitted, Link(store, "/team/m", "/a.txt", bob));
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.DeleteFile(Map(store, "/team/l", bob)));
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.RemoveEmptyDirectory(Map(store, "/team/l", bob)));
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.CreateDirectory(Map(store, "/team/l", bob)));
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.RenameEntry(Map(store, "/team/l", bob), Map(store, "/team/n", bob)));
        Assert.AreEqual(ContentChangeResult.Done, store.DeleteFile(Map(store, "/team/l", ann)));
    }

    [TestMethod]
    public async Task CreateLink_UnderAShareNameTheCallerMayNotRead_IsKeptApartAndListedOnlyToSuchCallers()
    {
        ContentStore store = await StoreWithShareAsync(new Dictionary<string, ContentShareAccess>(StringComparer.Ordinal) { ["ann"] = ContentShareAccess.ReadWrite });
        ContentCaller ann = ContentCaller.ForAccount("ann", "sftp");

        Assert.AreEqual(ContentLinkResult.Created, Link(store, "/team", "/a.txt"));

        Assert.AreEqual("/a.txt", store.ReadPeerLinkTarget(Map(store, "/team")));
        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/team", ann)));
        Assert.IsTrue(Listed(store, "/").Single(entry => entry.Name == "team").IsPeerLink);
        Assert.IsFalse(Listed(store, "/", ann).Single(entry => entry.Name == "team").IsPeerLink);
        Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(Map(store, "/team"), Map(store, "/moved")));
        Assert.AreEqual("/a.txt", store.ReadPeerLinkTarget(Map(store, "/moved")));
    }

    [TestMethod]
    public async Task GetPeerLinkStatus_ALink_ReportsItsTargetsByteLengthAndWhenItWasMade()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/\u00e9");

        ContentDirectoryEntry status = store.GetPeerLinkStatus(Map(store, "/l"))!;

        Assert.AreEqual(new ContentDirectoryEntry("l", ContentEntryKind.None, 3, Made) { IsPeerLink = true }, status);
        Assert.IsNull(store.GetPeerLinkStatus(Map(store, "/a.txt")));
        Assert.IsNull(store.GetPeerLinkStatus(Map(store, "/l/")));
        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/l/")));
    }

    [TestMethod]
    public async Task ListDirectory_ListsALinkAsItsTargetAndLeavesADanglingOneOut()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/f", "/a.txt");
        Link(store, "/d", "/dir");
        Link(store, "/gone", "/missing");
        Link(store, "/dir/inner", "/a.txt");

        ContentDirectoryEntry[] entries = Listed(store, "/");

        CollectionAssert.AreEqual(new[] { "a.txt", "d", "dir", "f" }, entries.Select(entry => entry.Name).ToArray());
        CollectionAssert.AreEqual(new[] { false, true, false, true }, entries.Select(entry => entry.IsPeerLink).ToArray());
        Assert.AreEqual(ContentEntryKind.Directory, entries[1].Kind);
        Assert.AreEqual(3L, entries[3].Length);
        CollectionAssert.AreEqual(new[] { "b.txt", "inner" }, Listed(store, "/d").Select(entry => entry.Name).ToArray());
    }

    [TestMethod]
    public async Task ListPeerLinks_ListsEveryLinkDanglingOnesToo()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/z", "/missing");
        Link(store, "/f", "/a.txt");
        Link(store, "/dir/inner", "/a.txt");

        IReadOnlyList<ContentDirectoryEntry> links = store.ListPeerLinks(Map(store, "/"), None);

        CollectionAssert.AreEqual(new[] { "f", "z" }, links.Select(entry => entry.Name).ToArray());
        Assert.AreEqual(8L, links[1].Length);
        Assert.IsEmpty(store.ListPeerLinks(Map(store, "/a.txt"), None));
        Assert.IsEmpty(store.ListPeerLinks(Map(store, "/.hidden"), None));
    }

    [TestMethod]
    public async Task ListPeerLinks_WithListingOff_IsEmpty()
    {
        ContentStore store = await StoreAsync(LinksOn with { ListDirectories = false });
        Link(store, "/f", "/a.txt");

        Assert.IsEmpty(store.ListPeerLinks(Map(store, "/"), None));
    }

    [TestMethod]
    public async Task DeleteFile_ALink_RemovesTheLinkNeverTheTarget()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/a.txt");
        fileSystem.SetFileReadOnly(Path.Join(Root, "a.txt"), true);

        Assert.AreEqual(ContentChangeResult.Absent, store.DeleteFile(Map(store, "/l/")));
        Assert.AreEqual(ContentChangeResult.Done, store.DeleteFile(Map(store, "/l")));

        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(Root, "a.txt")));
        Assert.AreEqual(new StoreChangedEvent(StoreKind.Content, StoreChange.Deleted, "/l", null, null), events.Events[^1]);
        Assert.HasCount(2, events.Events);
    }

    [TestMethod]
    public async Task DeleteFileForTheTest_ALink_RemovesTheLink()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/a.txt");

        Assert.AreEqual(ContentChangeResult.Done, store.DeleteFileForTheTest("/l"));

        Assert.IsNull(store.ReadLinkForTheTest("/l"));
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(Root, "a.txt")));
    }

    [TestMethod]
    public async Task RemoveAndCreateDirectory_OnALinkToADirectory_LeaveBothAlone()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/d", "/dir");

        Assert.AreEqual(ContentChangeResult.Absent, store.RemoveEmptyDirectory(Map(store, "/d")));
        Assert.AreEqual(ContentChangeResult.Absent, store.RemoveEmptyDirectory(Map(store, "/d/")));
        Assert.AreEqual(ContentChangeResult.Exists, store.CreateDirectory(Map(store, "/d")));
        Assert.AreEqual("/dir", store.ReadPeerLinkTarget(Map(store, "/d")));
    }

    [TestMethod]
    public async Task RemoveEmptyDirectory_HoldingALink_IsNotEmpty()
    {
        ContentStore store = await StoreAsync();
        fileSystem.CreateDirectory(Path.Join(Root, "empty"));
        Link(store, "/empty/l", "/missing");

        Assert.AreEqual(ContentChangeResult.NotEmpty, store.RemoveEmptyDirectory(Map(store, "/empty")));
    }

    [TestMethod]
    public async Task OpenUpload_RefusingAnExistingFile_AnswersExistsAtALink()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/dir/new.txt");

        ContentUploadOpeningOutcome outcome = await store.OpenUploadAsync(
            Map(store, "/l"),
            new ContentUploadOpening(StartsFromExistingBytes: false, CreatesMissingFile: true, RefusesExistingFile: true),
            None);

        Assert.AreEqual(ContentUploadOpeningResult.Exists, outcome.Result);
    }

    [TestMethod]
    public async Task RenameEntry_ALink_MovesTheLinkWithItsTargetAndPublishesRenamed()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/a.txt");

        Assert.AreEqual(ContentChangeResult.Done, store.RenameEntryWithoutReplacing(Map(store, "/l"), Map(store, "/dir/m")));

        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/l")));
        Assert.AreEqual("/a.txt", store.ReadPeerLinkTarget(Map(store, "/dir/m")));
        Assert.AreEqual(
            new StoreChangedEvent(StoreKind.Content, StoreChange.Renamed, "/dir/m", null, null) { PreviousName = "/l" },
            events.Events[^1]);
    }

    [TestMethod]
    [DataRow("/a.txt", ContentChangeResult.Exists, ContentChangeResult.Done)]
    [DataRow("/other", ContentChangeResult.Exists, ContentChangeResult.Exists)]
    [DataRow("/dir", ContentChangeResult.Exists, ContentChangeResult.Exists)]
    [DataRow("/l", ContentChangeResult.Exists, ContentChangeResult.Done)]
    [DataRow("/missing/x", ContentChangeResult.NoSuchDirectory, ContentChangeResult.NoSuchDirectory)]
    [DataRow("/.hidden", ContentChangeResult.NotPermitted, ContentChangeResult.NotPermitted)]
    [DataRow("/x/", ContentChangeResult.NotPermitted, ContentChangeResult.NotPermitted)]
    public async Task RenameEntry_ALinkOntoAPath_AnswersAsForAFile(string destination, ContentChangeResult withoutReplacing, ContentChangeResult replacing)
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/dir/b.txt");
        Link(store, "/other", "/a.txt");

        Assert.AreEqual(withoutReplacing, store.RenameEntryWithoutReplacing(Map(store, "/l"), Map(store, destination)));
        Assert.AreEqual(replacing, store.RenameEntry(Map(store, "/l"), Map(store, destination)));
    }

    [TestMethod]
    public async Task RenameEntry_ALinkAskedForWithATrailingSlash_IsAbsent()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/dir");

        Assert.AreEqual(ContentChangeResult.Absent, store.RenameEntry(Map(store, "/l/"), Map(store, "/m")));
    }

    [TestMethod]
    public async Task RenameEntry_AFileOntoALink_Exists()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/missing");

        Assert.AreEqual(ContentChangeResult.Exists, store.RenameEntry(Map(store, "/a.txt"), Map(store, "/l")));
        Assert.AreEqual("/missing", store.ReadPeerLinkTarget(Map(store, "/l")));
    }

    [TestMethod]
    public async Task RenameEntry_ADirectory_CarriesTheLinksBelowItWithTheirTargetsUnchanged()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/dir/l", "b.txt");

        Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(Map(store, "/dir"), Map(store, "/moved")));

        Assert.AreEqual("/dir/b.txt", store.ReadPeerLinkTarget(Map(store, "/moved/l")));
        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/dir/l")));
    }

    [TestMethod]
    public async Task ResetAndRestore_ReturnTheLinksOfTheirState()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/a.txt");
        ContentStoreSnapshot snapshot = await store.TakeSnapshotAsync(null, None);
        Link(store, "/later", "/a.txt");

        await store.RestoreAsync(snapshot, None);

        Assert.AreEqual("/a.txt", store.ReadPeerLinkTarget(Map(store, "/l")));
        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/later")));
        await store.ResetAsync(null, None);
        Assert.IsNull(store.ReadPeerLinkTarget(Map(store, "/l")));
    }

    [TestMethod]
    public void ReadLinkForTheTest_APathARequestMayNotName_Throws()
    {
        var store = new ContentStore(Root, fileSystem, LinksOn);

        Assert.ThrowsExactly<ArgumentException>(() => store.ReadLinkForTheTest("/.."));
        Assert.ThrowsExactly<ArgumentNullException>(() => store.CreateLinkForTheTest("/l", null!));
    }

    [TestMethod]
    public async Task AMappingOfALinkSinceRemoved_AnswersAsNoLink()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/a.txt");
        ContentPathMapping stale = Map(store, "/l");
        store.DeleteFile(Map(store, "/l"));

        Assert.IsNull(store.ReadPeerLinkTarget(stale));
        Assert.IsNull(store.GetPeerLinkStatus(stale));
        Assert.AreEqual(ContentChangeResult.Absent, store.DeleteFile(stale));
        Assert.HasCount(2, events.Events);
    }

    [TestMethod]
    public async Task CreateLinkForTheTest_AHiddenLinkPath_IsNotPermitted()
    {
        ContentStore store = await StoreAsync();

        Assert.AreEqual(ContentLinkResult.NotPermitted, store.CreateLinkForTheTest("/.hidden", "/a.txt"));
    }

    [TestMethod]
    public async Task RenameEntry_OntoALinkFromNothingOrFromAReadOnlyShare_SaysWhy()
    {
        ContentStore store = await StoreWithShareAsync(new Dictionary<string, ContentShareAccess>(StringComparer.Ordinal) { ["bob"] = ContentShareAccess.Read });
        ContentCaller bob = ContentCaller.ForAccount("bob", "sftp");
        Link(store, "/l", "/a.txt");

        Assert.AreEqual(ContentChangeResult.Absent, store.RenameEntry(Map(store, "/missing"), Map(store, "/l")));
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.RenameEntry(Map(store, "/team/t.txt", bob), Map(store, "/l", bob)));
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.RenameEntry(Map(store, "/l", bob), Map(store, "/team/x", bob)));
    }

    [TestMethod]
    public async Task RenameEntry_ALinkOntoItselfAskedForWithATrailingSlash_Exists()
    {
        ContentStore store = await StoreAsync();
        Link(store, "/l", "/dir");

        Assert.AreEqual(ContentChangeResult.Exists, store.RenameEntry(Map(store, "/l"), Map(store, "/l/")));
    }

    private static ContentCaller Caller() => ContentCaller.Anonymous("sftp");

    private static ContentPathMapping Map(ContentStore store, string path, ContentCaller? caller = null) =>
        store.MapRequestPathForCaller(path, caller ?? Caller());

    private static ContentLinkResult Link(ContentStore store, string path, string target, ContentCaller? caller = null) =>
        store.CreateLink(Map(store, path, caller), Encoding.UTF8.GetBytes(target));

    private static ContentDirectoryEntry[] Listed(ContentStore store, string path, ContentCaller? caller = null) =>
        [.. store.ListDirectory(Map(store, path, caller), None).Entries];

    private static Task<ContentUploadResult> WriteAsync(ContentStore store, string path, string text) =>
        store.WriteUploadAsync(Map(store, path), new MemoryStream(Encoding.UTF8.GetBytes(text)), None);

    private static async Task CreateFileAsync(InMemoryContentFileSystem target, string location, string text = "abc")
    {
        target.CreateDirectory(Path.GetDirectoryName(location)!);
        await using Stream stream = target.CreateFileForAsyncWrite(location);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(text));
    }

    // /a.txt and /dir/b.txt.
    private async Task<ContentStore> StoreAsync(ContentExposureOptions? options = null)
    {
        await CreateFileAsync(fileSystem, Path.Join(Root, "a.txt"));
        await CreateFileAsync(fileSystem, Path.Join(Root, "dir", "b.txt"));
        return new ContentStore(Root, fileSystem, options ?? LinksOn, [], [], events) { LinkClock = new SettableTimeProvider(Made) };
    }

    private async Task<ContentStore> StoreWithShareAsync(IReadOnlyDictionary<string, ContentShareAccess> grants)
    {
        await CreateFileAsync(fileSystem, Path.Join(Root, "a.txt"));
        await CreateFileAsync(teamFileSystem, Path.Join(TeamRoot, "t.txt"));
        return new ContentStore(
            Root,
            fileSystem,
            LinksOn,
            [new ContentShare("team", TeamRoot, teamFileSystem) { Grants = grants }],
            [],
            events);
    }
}
