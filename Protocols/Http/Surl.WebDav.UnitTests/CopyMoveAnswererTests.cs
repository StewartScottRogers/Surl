using System.Text;
using System.Xml.Linq;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.WebDav;

[TestClass]
public sealed class CopyMoveAnswererTests
{
    private static readonly ContentExposureOptions Uploads = new() { AllowUploads = true };

    private static readonly XNamespace Test = "urn:t";

    private static string Inside(params string[] parts) => Path.Join([InMemoryContentFileSystem.RootPath, .. parts]);

    private static WebDavRequest Request(
        string path,
        string? destination,
        string? overwrite = null,
        string? depth = null,
        string? host = null,
        string? ifField = null,
        ContentCaller? caller = null) =>
        new(path, depth, [], caller ?? WebDavTestContent.Caller, ifField, null, null, destination, overwrite, host);

    private static Task<WebDavAnswer> CopyAsync(ContentStore store, WebDavRequest request, WebDavState? state = null) =>
        new CopyMoveAnswerer(store, state).AnswerCopyAsync(request, CancellationToken.None);

    private static Task<WebDavAnswer> MoveAsync(ContentStore store, WebDavRequest request, WebDavState? state = null) =>
        new CopyMoveAnswerer(store, state).AnswerMoveAsync(request, CancellationToken.None);

    private static bool Exists(ContentStore store, string path) =>
        store.GetEntryStatus(store.MapRequestPathForCaller(path, WebDavTestContent.Caller)) is not null;

    private static string TextOf(ContentStore store, string path)
    {
        ContentPathMapping mapping = store.MapRequestPathForCaller(path, WebDavTestContent.Caller);
        ContentFileStatus status = store.GetFileStatus(mapping)!;
        using var buffer = new MemoryStream();
        store.CopyFileBytesAsync(mapping, ContentByteRange.WholeFile(status.Length), buffer, CancellationToken.None).GetAwaiter().GetResult();
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static ContentStore StoreWithTree(IContentFileSystem? shareFileSystem = null, ISurlEventPublisher? events = null, IFaultPlan? faults = null, bool shareReadOnly = false)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Inside("tree"));
        fileSystem.CreateDirectory(Inside("tree", "sub"));
        WebDavTestContent.AddFile(fileSystem, Inside("tree", "one.txt"), "1");
        WebDavTestContent.AddFile(fileSystem, Inside("tree", "sub", "two words.txt"), "22");
        WebDavTestContent.AddFile(fileSystem, Inside("readme.txt"), "hello");
        WebDavTestContent.AddFile(fileSystem, Inside("empty.txt"), string.Empty);
        WebDavTestContent.AddFile(fileSystem, Inside("other.txt"), "other");
        fileSystem.CreateDirectory(Inside("docs"));
        WebDavTestContent.AddFile(fileSystem, Inside("docs", "old.txt"), "old");
        ContentShare[] shares = shareFileSystem is null
            ? []
            : [new ContentShare("team", InMemoryContentFileSystem.RootPath, shareFileSystem) { IsReadOnly = shareReadOnly }];
        return new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads, shares, [], events, faults);
    }

    [TestMethod]
    public void Constructor_NullStore_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new CopyMoveAnswerer(null!));
    }

    [TestMethod]
    public async Task Answer_NullRequest_Throws()
    {
        var answerer = new CopyMoveAnswerer(StoreWithTree());

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => answerer.AnswerCopyAsync(null!, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => answerer.AnswerMoveAsync(null!, CancellationToken.None));
    }

    // RFC 4918 section 9.8.5: 201 Created when the destination is new.
    [TestMethod]
    public async Task Copy_FileToANewPlace_Is201WithAnEmptyBodyAndBothFilesExist()
    {
        ContentStore store = StoreWithTree();

        WebDavAnswer answer = await CopyAsync(store, Request("/readme.txt", "/docs/copy.txt"));

        Assert.AreEqual(201, answer.StatusCode);
        Assert.AreEqual("0", WebDavTestContent.FieldOf(answer, "Content-Length"));
        Assert.AreEqual("hello", TextOf(store, "/readme.txt"));
        Assert.AreEqual("hello", TextOf(store, "/docs/copy.txt"));
    }

    [TestMethod]
    public async Task Copy_EmptyFile_Is201()
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(201, (await CopyAsync(store, Request("/empty.txt", "/docs/e.txt"))).StatusCode);
        Assert.AreEqual(string.Empty, TextOf(store, "/docs/e.txt"));
    }

    // Section 9.8.5: 204 No Content when an existing destination was overwritten.
    [TestMethod]
    public async Task Copy_FileOverAnExistingFile_Is204AndTheDestinationHasTheNewBytes()
    {
        ContentStore store = StoreWithTree();

        WebDavAnswer answer = await CopyAsync(store, Request("/readme.txt", "/other.txt", overwrite: "T"));

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsEmpty(answer.Body);
        Assert.AreEqual("hello", TextOf(store, "/other.txt"));
    }

    [TestMethod]
    public async Task Copy_FileWithADepthOfZero_IgnoresTheDepth()
    {
        Assert.AreEqual(201, (await CopyAsync(StoreWithTree(), Request("/readme.txt", "/docs/copy.txt", depth: "0"))).StatusCode);
    }

    // Section 9.8.4: Overwrite F over an existing destination fails the precondition.
    [TestMethod]
    [DataRow("F")]
    [DataRow(" f ")]
    public async Task Copy_OverwriteFalseOverAnExistingDestination_Is412AndNothingChanges(string overwrite)
    {
        ContentStore store = StoreWithTree();

        WebDavAnswer answer = await CopyAsync(store, Request("/readme.txt", "/other.txt", overwrite));

        Assert.AreEqual(412, answer.StatusCode);
        Assert.AreEqual("other", TextOf(store, "/other.txt"));
    }

    [TestMethod]
    public async Task Copy_OverwriteFalseOverAMissingDestination_Is201()
    {
        Assert.AreEqual(201, (await CopyAsync(StoreWithTree(), Request("/readme.txt", "/docs/new.txt", overwrite: "F"))).StatusCode);
    }

    [TestMethod]
    [DataRow("maybe")]
    [DataRow("")]
    public async Task Copy_OverwriteThatIsNeitherTNorF_Is400(string overwrite)
    {
        Assert.AreEqual(400, (await CopyAsync(StoreWithTree(), Request("/readme.txt", "/docs/new.txt", overwrite))).StatusCode);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("relative/path")]
    [DataRow("ftp://localhost/x")]
    [DataRow("http://")]
    public async Task Copy_MissingOrUnusableDestination_Is400(string? destination)
    {
        Assert.AreEqual(400, (await CopyAsync(StoreWithTree(), Request("/readme.txt", destination, host: "localhost"))).StatusCode);
    }

    // Section 9.8.5: 502 Bad Gateway when the destination is on another server.
    [TestMethod]
    [DataRow("http://elsewhere/docs/x.txt", "localhost")]
    [DataRow("http://localhost:8080/docs/x.txt", "localhost")]
    [DataRow("http://localhost/docs/x.txt", null)]
    [DataRow("http://localhost/docs/x.txt", "bad host")]
    public async Task CopyAndMove_DestinationOnAnotherAuthority_Is502AndNothingChanges(string destination, string? host)
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(502, (await CopyAsync(store, Request("/readme.txt", destination, host: host))).StatusCode);
        Assert.AreEqual(502, (await MoveAsync(store, Request("/readme.txt", destination, host: host))).StatusCode);
        Assert.IsTrue(Exists(store, "/readme.txt"));
        Assert.IsFalse(Exists(store, "/docs/x.txt"));
    }

    [TestMethod]
    [DataRow("http://LOCALHOST/docs/x.txt", "localhost")]
    [DataRow("http://localhost:80/docs/x.txt", "localhost")]
    [DataRow("http://localhost/docs/x.txt", "localhost:80")]
    [DataRow("https://localhost:8443/docs/x.txt", "localhost:8443")]
    [DataRow("http://localhost/docs/x.txt?a=b", "localhost")]
    [DataRow("http://localhost/docs/x.txt#top", "localhost")]
    [DataRow("/docs/x.txt?a=b#top", null)]
    public async Task Copy_DestinationOnTheSameAuthority_IsMappedLikeAnyPath(string destination, string? host)
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(201, (await CopyAsync(store, Request("/readme.txt", destination, host: host))).StatusCode);
        Assert.IsTrue(Exists(store, "/docs/x.txt"));
    }

    [TestMethod]
    public async Task Copy_DestinationWithEncodedSpace_IsDecodedOnce()
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(201, (await CopyAsync(store, Request("/readme.txt", "http://localhost/docs/a%20b.txt", host: "localhost"))).StatusCode);
        Assert.IsTrue(Exists(store, "/docs/a b.txt"));
    }

    [TestMethod]
    public async Task Copy_DestinationThatIsTheHostOnly_NamesTheRootAndIs403()
    {
        Assert.AreEqual(403, (await CopyAsync(StoreWithTree(), Request("/readme.txt", "http://localhost", host: "localhost"))).StatusCode);
    }

    [TestMethod]
    public async Task Copy_MissingSource_Is404()
    {
        Assert.AreEqual(404, (await CopyAsync(StoreWithTree(), Request("/nothing", "/docs/x"))).StatusCode);
    }

    [TestMethod]
    [DataRow("/%2e%2e/etc")]
    [DataRow("/docs/../../x")]
    public async Task Copy_SourceOrDestinationThatEscapesTheRoot_Is403(string escaping)
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(403, (await CopyAsync(store, Request(escaping, "/docs/x"))).StatusCode);
        Assert.AreEqual(403, (await CopyAsync(store, Request("/readme.txt", escaping))).StatusCode);
    }

    [TestMethod]
    public async Task Copy_DestinationWithBadPercentEncoding_Is400()
    {
        Assert.AreEqual(400, (await CopyAsync(StoreWithTree(), Request("/readme.txt", "/docs/%zz"))).StatusCode);
    }

    [TestMethod]
    public async Task Copy_DestinationWithoutAFolderAbove_Is409AndNoFolderIsMade()
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(409, (await CopyAsync(store, Request("/readme.txt", "/nowhere/x.txt"))).StatusCode);
        Assert.AreEqual(409, (await CopyAsync(store, Request("/readme.txt", "/other.txt/x.txt"))).StatusCode);
        Assert.IsFalse(Exists(store, "/nowhere"));
    }

    // Section 9.8.5: 403 when source and destination are the same resource, or one holds the other.
    [TestMethod]
    [DataRow("/readme.txt", "/readme.txt")]
    [DataRow("/tree", "/tree/")]
    [DataRow("/tree", "/tree/sub/inside")]
    [DataRow("/tree/sub", "/tree")]
    [DataRow("/tree/one.txt", "/")]
    public async Task CopyAndMove_SameResourceOrOneInsideTheOther_Is403(string source, string destination)
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(403, (await CopyAsync(store, Request(source, destination))).StatusCode);
        Assert.AreEqual(403, (await MoveAsync(store, Request(source, destination))).StatusCode);
        Assert.IsTrue(Exists(store, "/tree/sub/two%20words.txt"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("infinity")]
    [DataRow("Infinity")]
    public async Task Copy_FolderWithDepthInfinityOrNone_CopiesEverythingUnderIt(string? depth)
    {
        ContentStore store = StoreWithTree();

        WebDavAnswer answer = await CopyAsync(store, Request("/tree", "/docs/tree-copy", depth: depth));

        Assert.AreEqual(201, answer.StatusCode);
        Assert.AreEqual("1", TextOf(store, "/docs/tree-copy/one.txt"));
        Assert.AreEqual("22", TextOf(store, "/docs/tree-copy/sub/two%20words.txt"));
        Assert.AreEqual("22", TextOf(store, "/tree/sub/two%20words.txt"));
    }

    [TestMethod]
    public async Task Copy_FolderWithATrailingSlashOnBoth_Is201()
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(201, (await CopyAsync(store, Request("/tree/", "/docs/t/"))).StatusCode);
        Assert.IsTrue(Exists(store, "/docs/t/sub/two%20words.txt"));
    }

    // Section 9.8.3: Depth 0 copies the collection and its properties but none of its members.
    [TestMethod]
    public async Task Copy_FolderWithDepthZero_MakesAnEmptyFolder()
    {
        ContentStore store = StoreWithTree();

        WebDavAnswer answer = await CopyAsync(store, Request("/tree", "/docs/shell", depth: "0"));

        Assert.AreEqual(201, answer.StatusCode);
        Assert.IsTrue(Exists(store, "/docs/shell"));
        Assert.IsFalse(Exists(store, "/docs/shell/one.txt"));
    }

    [TestMethod]
    [DataRow("1")]
    [DataRow("2")]
    public async Task Copy_FolderWithADepthOfOneOrInvalid_Is400(string depth)
    {
        Assert.AreEqual(400, (await CopyAsync(StoreWithTree(), Request("/tree", "/docs/x", depth: depth))).StatusCode);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("1")]
    [DataRow("junk")]
    public async Task Move_FolderWithADepthOtherThanInfinity_Is400AndTheFolderStays(string depth)
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(400, (await MoveAsync(store, Request("/tree", "/docs/x", depth: depth))).StatusCode);
        Assert.IsTrue(Exists(store, "/tree"));
    }

    [TestMethod]
    public async Task Copy_FolderOverAnExistingFolder_Is204AndTheOldMembersAreGone()
    {
        ContentStore store = StoreWithTree();

        WebDavAnswer answer = await CopyAsync(store, Request("/tree", "/docs"));

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsFalse(Exists(store, "/docs/old.txt"));
        Assert.IsTrue(Exists(store, "/docs/one.txt"));
    }

    [TestMethod]
    public async Task Copy_FileOverAnExistingFolder_Is204()
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(204, (await CopyAsync(store, Request("/readme.txt", "/docs"))).StatusCode);
        Assert.AreEqual("hello", TextOf(store, "/docs"));
    }

    [TestMethod]
    public async Task Copy_OverAReadOnlyDestination_AnswersWhyItCouldNotBeReplaced()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        WebDavTestContent.AddFile(fileSystem, Inside("a.txt"), "a");
        WebDavTestContent.AddFile(fileSystem, Inside("b.txt"), "b");
        fileSystem.SetFileReadOnly(Inside("b.txt"), true);
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads);

        WebDavAnswer answer = await CopyAsync(store, Request("/a.txt", "/b.txt"));

        Assert.AreEqual(403, answer.StatusCode);
        Assert.AreEqual("b", TextOf(store, "/b.txt"));
    }

    [TestMethod]
    public async Task Copy_WithUploadsOff_Is403()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        WebDavTestContent.AddFile(fileSystem, Inside("a.txt"), "a");
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions());

        Assert.AreEqual(403, (await CopyAsync(store, Request("/a.txt", "/b.txt"))).StatusCode);
        Assert.AreEqual(403, (await CopyAsync(store, Request("/a.txt", "/b.txt", depth: "0"))).StatusCode);
    }

    [TestMethod]
    public async Task Copy_FolderWithUploadsOff_Is403()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Inside("d"));
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions());

        Assert.AreEqual(403, (await CopyAsync(store, Request("/d", "/e"))).StatusCode);
    }

    [TestMethod]
    public async Task Copy_FolderNestedPastTheLimit_Is207NamingTheFolderThatIsTooDeep()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        string path = Inside("top");
        fileSystem.CreateDirectory(path);
        for (int level = 0; level < CopyMoveAnswerer.MaxFolderDepth; level++)
        {
            path = Path.Join(path, "d");
            fileSystem.CreateDirectory(path);
        }

        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads);

        WebDavAnswer answer = await CopyAsync(store, Request("/top", "/copy"));

        Assert.AreEqual(207, answer.StatusCode);
        string[] hrefs = WebDavTestContent.Hrefs(answer);
        Assert.HasCount(1, hrefs);
        Assert.IsTrue(hrefs[0].EndsWith("/d/", StringComparison.Ordinal));
        XElement response = WebDavTestContent.ResponseOf(answer, hrefs[0]);
        Assert.AreEqual("HTTP/1.1 403 Forbidden", response.Element(XName.Get("status", "DAV:"))!.Value);
    }

    // Section 9.8.5 and ADR-0213: a folder copy that runs out of space part way is 207 with 507 for the member.
    [TestMethod]
    public async Task Copy_FolderWhenTheStoreRunsOutOfSpace_Is207Naming507ForEachFile()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Inside("d"));
        WebDavTestContent.AddFile(fileSystem, Inside("d", "f.txt"), "f");
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads, [], [], null, new OutOfSpaceFaultPlan());

        WebDavAnswer answer = await CopyAsync(store, Request("/d", "/e"));

        Assert.AreEqual(207, answer.StatusCode);
        Assert.AreEqual("/e/f.txt", WebDavTestContent.Hrefs(answer).Single());
        Assert.AreEqual("HTTP/1.1 507 Insufficient Storage", WebDavTestContent.ResponseOf(answer, "/e/f.txt").Element(XName.Get("status", "DAV:"))!.Value);
    }

    [TestMethod]
    public async Task Copy_FileWhenTheStoreRunsOutOfSpace_Is507()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        WebDavTestContent.AddFile(fileSystem, Inside("f.txt"), "f");
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads, [], [], null, new OutOfSpaceFaultPlan());

        Assert.AreEqual(507, (await CopyAsync(store, Request("/f.txt", "/g.txt"))).StatusCode);
    }

    [TestMethod]
    public async Task Copy_NamesAtMostMaxFailuresNamedMembersInThe207()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Inside("d"));
        for (int index = 0; index < 3; index++)
        {
            WebDavTestContent.AddFile(fileSystem, Inside("d", "f" + index + ".txt"), "f");
        }

        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads, [], [], null, new OutOfSpaceFaultPlan());

        Assert.HasCount(3, WebDavTestContent.Hrefs(await CopyAsync(store, Request("/d", "/e"))));
        Assert.AreEqual(10_000, CopyMoveAnswerer.MaxFailuresNamed);
    }

    [TestMethod]
    public async Task Copy_PublishesTheContentStoresEventsForEachChange()
    {
        var events = new RecordingSurlEventPublisher();
        ContentStore store = StoreWithTree(events: events);
        ContentCaller caller = WebDavTestContent.Caller.WithExchange(7);

        Assert.AreEqual(201, (await CopyAsync(store, Request("/tree", "/docs/t", caller: caller))).StatusCode);

        StoreChangedEvent[] changes = [.. events.Events.Cast<StoreChangedEvent>()];
        CollectionAssert.AreEqual(
            new[] { StoreChangeName.Created, StoreChangeName.Written, StoreChangeName.Created, StoreChangeName.Written },
            changes.Select(change => change.Change).ToArray());
        Assert.IsTrue(changes.All(change => change.ExchangeId == 7));
    }

    // Section 9.9: MOVE removes the source.
    [TestMethod]
    public async Task Move_FileToANewPlace_Is201AndTheSourceIsGone()
    {
        ContentStore store = StoreWithTree();

        WebDavAnswer answer = await MoveAsync(store, Request("/readme.txt", "/docs/moved.txt"));

        Assert.AreEqual(201, answer.StatusCode);
        Assert.IsFalse(Exists(store, "/readme.txt"));
        Assert.AreEqual("hello", TextOf(store, "/docs/moved.txt"));
    }

    [TestMethod]
    public async Task Move_FileOverAnExistingFile_Is204()
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(204, (await MoveAsync(store, Request("/readme.txt", "/other.txt"))).StatusCode);
        Assert.AreEqual("hello", TextOf(store, "/other.txt"));
        Assert.IsFalse(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public async Task Move_OverwriteFalseOverAnExistingDestination_Is412AndNothingMoves()
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(412, (await MoveAsync(store, Request("/readme.txt", "/other.txt", "F"))).StatusCode);
        Assert.IsTrue(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public async Task Move_FolderWithEverythingUnderIt_ArrivesWholeAndTheSourceIsGone()
    {
        ContentStore store = StoreWithTree();

        Assert.AreEqual(201, (await MoveAsync(store, Request("/tree", "/docs/moved", depth: "infinity"))).StatusCode);
        Assert.IsFalse(Exists(store, "/tree"));
        Assert.AreEqual("22", TextOf(store, "/docs/moved/sub/two%20words.txt"));
    }

    [TestMethod]
    public async Task Move_PublishesOneRenamedChange()
    {
        var events = new RecordingSurlEventPublisher();
        ContentStore store = StoreWithTree(events: events);

        await MoveAsync(store, Request("/readme.txt", "/docs/moved.txt"));

        StoreChangedEvent change = events.Events.Cast<StoreChangedEvent>().Single();
        Assert.AreEqual(StoreChangeName.Renamed, change.Change);
    }

    // ADR-0213 decision 5: a move the store cannot rename (across shares) is a copy then a delete.
    [TestMethod]
    public async Task Move_AcrossShares_CopiesThenDeletesTheSource()
    {
        ContentStore store = StoreWithTree(new InMemoryContentFileSystem(TimeProvider.System));

        Assert.AreEqual(201, (await MoveAsync(store, Request("/tree", "/team/tree"))).StatusCode);
        Assert.IsFalse(Exists(store, "/tree"));
        Assert.AreEqual("22", TextOf(store, "/team/tree/sub/two%20words.txt"));

        Assert.AreEqual(201, (await MoveAsync(store, Request("/readme.txt", "/team/readme.txt"))).StatusCode);
        Assert.AreEqual(204, (await MoveAsync(store, Request("/other.txt", "/team/readme.txt"))).StatusCode);
        Assert.IsFalse(Exists(store, "/other.txt"));
    }

    [TestMethod]
    public async Task Move_AcrossSharesWhenTheDestinationShareIsReadOnly_Is403AndTheSourceStays()
    {
        ContentStore store = StoreWithTree(new InMemoryContentFileSystem(TimeProvider.System), shareReadOnly: true);

        Assert.AreEqual(403, (await MoveAsync(store, Request("/tree", "/team/tree"))).StatusCode);
        Assert.AreEqual(403, (await MoveAsync(store, Request("/readme.txt", "/team/readme.txt"))).StatusCode);
        Assert.IsTrue(Exists(store, "/tree/one.txt"));
        Assert.IsTrue(Exists(store, "/readme.txt"));
    }

    [TestMethod]
    public async Task Move_AcrossSharesWhenSomeMembersFailToCopy_Is207AndTheSourceStays()
    {
        var shareFileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Inside("d"));
        WebDavTestContent.AddFile(fileSystem, Inside("d", "f.txt"), "f");
        var store = new ContentStore(
            InMemoryContentFileSystem.RootPath,
            fileSystem,
            Uploads,
            [new ContentShare("team", InMemoryContentFileSystem.RootPath, shareFileSystem)],
            [],
            null,
            new OutOfSpaceFaultPlan());

        WebDavAnswer answer = await MoveAsync(store, Request("/d", "/team/d"));

        Assert.AreEqual(207, answer.StatusCode);
        Assert.IsTrue(Exists(store, "/d/f.txt"));
    }

    [TestMethod]
    public async Task Move_AcrossSharesWhenTheSourceCannotBeDeleted_AnswersTheDeleteAnswer()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Inside("d"));
        WebDavTestContent.AddFile(fileSystem, Inside("d", "f.txt"), "f");
        var store = new ContentStore(
            InMemoryContentFileSystem.RootPath,
            fileSystem,
            Uploads,
            [new ContentShare("team", InMemoryContentFileSystem.RootPath, new InMemoryContentFileSystem(TimeProvider.System))],
            []);
        fileSystem.SetFileReadOnly(Inside("d", "f.txt"), true);

        WebDavAnswer answer = await MoveAsync(store, Request("/d", "/team/d"));

        Assert.AreEqual(207, answer.StatusCode);
        Assert.IsTrue(Exists(store, "/d/f.txt"));
    }

    // Section 9.8.2: dead properties are copied; 9.9.1: they are moved.
    [TestMethod]
    public async Task Copy_CarriesTheDeadPropertiesOfEveryCopiedResource()
    {
        ContentStore store = StoreWithTree();
        var state = new WebDavState();
        Tag(state, "/tree", "folder");
        Tag(state, "/tree/sub/two%20words.txt", "deep");

        Assert.AreEqual(201, (await CopyAsync(store, Request("/tree", "/docs/t"), state)).StatusCode);

        Assert.AreEqual("folder", state.PropertiesOf("/docs/t").Single().Value);
        Assert.AreEqual("deep", state.PropertiesOf("/docs/t/sub/two%20words.txt").Single().Value);
        Assert.AreEqual("folder", state.PropertiesOf("/tree").Single().Value);
    }

    [TestMethod]
    public async Task Copy_FolderWithDepthZero_CarriesTheFoldersPropertiesButNotItsMembers()
    {
        ContentStore store = StoreWithTree();
        var state = new WebDavState();
        Tag(state, "/tree", "folder");
        Tag(state, "/tree/one.txt", "member");

        await CopyAsync(store, Request("/tree", "/docs/t", depth: "0"), state);

        Assert.AreEqual("folder", state.PropertiesOf("/docs/t").Single().Value);
        Assert.IsEmpty(state.PropertiesOf("/docs/t/one.txt"));
    }

    [TestMethod]
    public async Task Copy_OverADestinationDropsItsOldProperties()
    {
        ContentStore store = StoreWithTree();
        var state = new WebDavState();
        Tag(state, "/other.txt", "stale");

        Assert.AreEqual(204, (await CopyAsync(store, Request("/readme.txt", "/other.txt"), state)).StatusCode);

        Assert.IsEmpty(state.PropertiesOf("/other.txt"));
    }

    [TestMethod]
    public async Task Copy_WhenThePropertiesDoNotFitInTheState_Is507()
    {
        ContentStore store = StoreWithTree();
        var state = new WebDavState();
        for (int resource = 0; resource < WebDavState.MaxPropertiesInAll / WebDavState.MaxPropertiesPerResource; resource++)
        {
            FillWith(state, "/fill" + resource, WebDavState.MaxPropertiesPerResource);
        }

        FillWith(state, "/fill-rest", (WebDavState.MaxPropertiesInAll % WebDavState.MaxPropertiesPerResource) - 1);
        Tag(state, "/readme.txt", "x");
        Assert.AreEqual(WebDavState.MaxPropertiesInAll, state.Snapshot().DeadProperties.Count);
        ContentStore withRoom = store;

        Assert.AreEqual(507, (await CopyAsync(withRoom, Request("/readme.txt", "/docs/copy.txt"), state)).StatusCode);
    }

    [TestMethod]
    public async Task Move_RenamedFolder_MovesItsPropertiesAndDropsItsLocks()
    {
        ContentStore store = StoreWithTree();
        (WebDavState state, _) = LockTestKit.NewState();
        Tag(state, "/tree", "folder");
        Tag(state, "/tree/one.txt", "member");
        state.Locks.TryGrant("/tree", true, true, null, "alice", 600, out _);

        WebDavAnswer answer = await MoveAsync(store, Request("/tree", "/docs/t", ifField: "(<" + state.Locks.All()[0].Token + ">)"), state);

        Assert.AreEqual(201, answer.StatusCode);
        Assert.IsEmpty(state.PropertiesOf("/tree"));
        Assert.AreEqual("folder", state.PropertiesOf("/docs/t").Single().Value);
        Assert.AreEqual("member", state.PropertiesOf("/docs/t/one.txt").Single().Value);
        Assert.IsEmpty(state.Locks.All());
    }

    [TestMethod]
    public async Task Move_AcrossShares_CarriesThePropertiesAndDropsTheSourceEntries()
    {
        ContentStore store = StoreWithTree(new InMemoryContentFileSystem(TimeProvider.System));
        var state = new WebDavState();
        Tag(state, "/readme.txt", "kept");

        Assert.AreEqual(201, (await MoveAsync(store, Request("/readme.txt", "/team/readme.txt"), state)).StatusCode);

        Assert.AreEqual("kept", state.PropertiesOf("/team/readme.txt").Single().Value);
        Assert.IsEmpty(state.PropertiesOf("/readme.txt"));
    }

    [TestMethod]
    public async Task Move_OverADestinationReplacesItsPropertiesWithTheSources()
    {
        ContentStore store = StoreWithTree();
        var state = new WebDavState();
        Tag(state, "/other.txt", "stale");
        Tag(state, "/readme.txt", "fresh");

        await MoveAsync(store, Request("/readme.txt", "/other.txt"), state);

        Assert.AreEqual("fresh", state.PropertiesOf("/other.txt").Single().Value);
    }

    // Section 7: a write to a locked destination needs the lock's token.
    [TestMethod]
    public async Task Copy_ToALockedFile_Is423UntilTheTokenIsSubmitted()
    {
        ContentStore store = StoreWithTree();
        (WebDavState state, _) = LockTestKit.NewState();
        state.Locks.TryGrant("/other.txt", true, false, null, "alice", 600, out WebDavLock? held);
        string token = held!.Token;

        WebDavAnswer refused = await CopyAsync(store, Request("/readme.txt", "/other.txt"), state);
        WebDavAnswer allowed = await CopyAsync(store, Request("/readme.txt", "/other.txt", ifField: "</other.txt> (<" + token + ">)"), state);

        Assert.AreEqual(423, refused.StatusCode);
        Assert.AreEqual("other", token is null ? null : "other");
        Assert.AreEqual(204, allowed.StatusCode);
    }

    [TestMethod]
    public async Task Copy_IntoALockedFolder_Is423()
    {
        ContentStore store = StoreWithTree();
        (WebDavState state, _) = LockTestKit.NewState();
        state.Locks.TryGrant("/docs", true, true, null, "alice", 600, out _);

        Assert.AreEqual(423, (await CopyAsync(store, Request("/readme.txt", "/docs/new.txt"), state)).StatusCode);
        Assert.IsFalse(Exists(store, "/docs/new.txt"));
    }

    [TestMethod]
    public async Task Copy_OfALockedSource_Is201BecauseTheSourceIsOnlyRead()
    {
        ContentStore store = StoreWithTree();
        (WebDavState state, _) = LockTestKit.NewState();
        state.Locks.TryGrant("/readme.txt", true, false, null, "alice", 600, out _);

        Assert.AreEqual(201, (await CopyAsync(store, Request("/readme.txt", "/docs/c.txt"), state)).StatusCode);
    }

    [TestMethod]
    public async Task Move_OfALockedSource_Is423UntilTheTokenIsSubmitted()
    {
        ContentStore store = StoreWithTree();
        (WebDavState state, _) = LockTestKit.NewState();
        state.Locks.TryGrant("/readme.txt", true, false, null, "alice", 600, out WebDavLock? held);

        Assert.AreEqual(423, (await MoveAsync(store, Request("/readme.txt", "/docs/m.txt"), state)).StatusCode);
        Assert.IsTrue(Exists(store, "/readme.txt"));
        Assert.AreEqual(201, (await MoveAsync(store, Request("/readme.txt", "/docs/m.txt", ifField: "(<" + held!.Token + ">)"), state)).StatusCode);
    }

    [TestMethod]
    public async Task Copy_WithAMalformedIfField_Is400()
    {
        (WebDavState state, _) = LockTestKit.NewState();

        Assert.AreEqual(400, (await CopyAsync(StoreWithTree(), Request("/readme.txt", "/docs/x", ifField: "nonsense"), state)).StatusCode);
    }

    private static void Tag(WebDavState state, string key, string value) =>
        FillWith(state, key, 1, value);

    private static void FillWith(WebDavState state, string key, int count, string value = "v")
    {
        DeadPropertyInstruction[] instructions =
        [
            .. Enumerable.Range(0, count).Select(index => new DeadPropertyInstruction(true, new XElement(Test + (index == 0 ? "tag" : "tag" + index), value))),
        ];
        Assert.AreEqual(-1, state.Apply(key, instructions));
    }
}
