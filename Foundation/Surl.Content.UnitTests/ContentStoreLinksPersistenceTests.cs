using System.Text;

namespace Surl.Content;

/// <summary>
/// With a data directory, peer links survive a restart in <c>&lt;served root&gt;/.surl/links</c>
/// (ADR-0242 decision 9), and no file there, however it was tampered with, reaches outside the root.
/// </summary>
[TestClass]
public sealed class ContentStoreLinksPersistenceTests
{
    private static readonly string Root = Path.Join("/", "srv", "keptlinks");

    private static readonly string StateFolder = Path.Join(Root, ".surl");

    private static readonly string LinksPath = Path.Join(StateFolder, "links");

    private static readonly DateTimeOffset Made = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static readonly byte[] Header = "SURL-LINKS-1\n"u8.ToArray();

    private static readonly ContentExposureOptions LinksOn = new()
    {
        AllowPeerLinks = true,
        AllowUploads = true,
        ListDirectories = true,
    };

    private readonly InMemoryContentFileSystem fileSystem = new(TimeProvider.System);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task LoadAndPersistLinksAsync_ALinkMadeThroughOneStore_IsFollowedByTheNextOverTheSameFolder()
    {
        ContentStore first = await LoadedStoreAsync();
        Assert.AreEqual(ContentLinkResult.Created, Link(first, "/l", "/a.txt"));

        ContentStore second = await LoadedStoreAsync();

        Assert.AreEqual("/a.txt", second.ReadPeerLinkTarget(Map(second, "/l")));
        Assert.AreEqual(3L, second.GetFileStatus(Map(second, "/l"))!.Length);
        Assert.AreEqual(Made, second.GetPeerLinkStatus(Map(second, "/l"))!.LastModifiedUtc);
    }

    [TestMethod]
    public async Task CreateLink_WritesThePinnedBytesInOrdinalKeyOrder()
    {
        ContentStore store = await LoadedStoreAsync();

        Link(store, "/m", "/dir");
        Link(store, "/l", "/a.txt");

        CollectionAssert.AreEqual(LinksFile(2, ("/l", "/a.txt", Made.UtcTicks), ("/m", "/dir", Made.UtcTicks)), ReadLinksFile());
        Assert.AreEqual(LinksPath, store.LinkRecordsPath);
        CollectionAssert.AreEqual(new[] { "links" }, fileSystem.EnumerateDirectoryEntryNames(StateFolder).ToArray());
    }

    [TestMethod]
    public async Task ARemovedOrRenamedLink_IsSoInTheNextStore()
    {
        ContentStore first = await LoadedStoreAsync();
        Link(first, "/removed", "/a.txt");
        Link(first, "/old", "/a.txt");
        Link(first, "/dir/inside", "/a.txt");

        Assert.AreEqual(ContentChangeResult.Done, first.DeleteFile(Map(first, "/removed")));
        Assert.AreEqual(ContentChangeResult.Done, first.RenameEntry(Map(first, "/old"), Map(first, "/new")));
        Assert.AreEqual(ContentChangeResult.Done, first.RenameEntry(Map(first, "/dir"), Map(first, "/moved")));
        ContentStore second = await LoadedStoreAsync();

        Assert.IsNull(second.ReadLinkForTheTest("/removed"));
        Assert.IsNull(second.ReadLinkForTheTest("/old"));
        Assert.AreEqual("/a.txt", second.ReadLinkForTheTest("/new"));
        Assert.AreEqual("/a.txt", second.ReadLinkForTheTest("/moved/inside"));
    }

    [TestMethod]
    public async Task ResetAndRestore_OfAStoreInMemory_RewriteTheFile()
    {
        ContentStore store = await LoadedStoreAsync();
        Link(store, "/l", "/a.txt");
        ContentStoreSnapshot snapshot = await store.TakeSnapshotAsync(null, TestContext.CancellationToken);

        await store.ResetAsync(null, TestContext.CancellationToken);
        CollectionAssert.AreEqual(LinksFile(0), ReadLinksFile());

        await store.RestoreAsync(snapshot, TestContext.CancellationToken);
        CollectionAssert.AreEqual(LinksFile(1, ("/l", "/a.txt", Made.UtcTicks)), ReadLinksFile());
    }

    [TestMethod]
    public async Task ChangesThatTouchNoLink_WriteNothing()
    {
        ContentStore store = await LoadedStoreAsync();

        store.RenameEntry(Map(store, "/a.txt"), Map(store, "/c.txt"));
        store.DeleteFile(Map(store, "/c.txt"));
        store.SaveUnsavedLinks();

        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(LinksPath));
    }

    [TestMethod]
    public async Task AStoreNeverToldToPersist_WritesNothing()
    {
        ContentStore store = await StoreAsync(fileSystem);

        Link(store, "/l", "/a.txt");
        store.SaveUnsavedLinks();

        Assert.IsNull(store.LinkRecordsPath);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(StateFolder));
    }

    [TestMethod]
    public async Task LoadAndPersistLinksAsync_WithPeerLinksOff_FollowsNothingAndLeavesTheFile()
    {
        byte[] kept = LinksFile(1, ("/l", "/a.txt", 0));
        WriteLinksFile(kept);
        ContentStore store = await StoreAsync(fileSystem, LinksOn with { AllowPeerLinks = false });

        await store.LoadAndPersistLinksAsync(TestContext.CancellationToken);
        store.SaveUnsavedLinks();

        Assert.IsNull(store.LinkRecordsPath);
        Assert.IsNull(store.ReadLinkForTheTest("/l"));
        Assert.AreEqual(ContentEntryKind.None, Map(store, "/l").EntryKind);
        CollectionAssert.AreEqual(kept, ReadLinksFile());
    }

    [TestMethod]
    public async Task TheLinksFile_IsNeverServed()
    {
        ContentStore store = await LoadedStoreAsync();
        Link(store, "/l", "/a.txt");

        ContentPathMapping mapping = Map(store, "/.surl/links");

        Assert.IsNull(store.GetFileStatus(mapping));
        Assert.IsNull(store.GetEntryStatus(mapping));
        Assert.AreEqual(ContentLinkResult.RefusedTarget, Link(store, "/peek", "/.surl/links"));
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(LinksPath));
    }

    [TestMethod]
    [DataRow("/l", "/../secret.txt")]
    [DataRow("/l", "/dir/../../secret.txt")]
    [DataRow("/l", "/..")]
    [DataRow("/l", "../secret.txt")]
    [DataRow("/l", "secret.txt")]
    [DataRow("/l", "")]
    [DataRow("/l", "//secret.txt")]
    [DataRow("/l", "/dir/")]
    [DataRow("/l", "/./a.txt")]
    [DataRow("/l", "/..\\..\\secret.txt")]
    [DataRow("/l", "/c:/secret.txt")]
    [DataRow("/l", "/.surl/links")]
    [DataRow("/l", "/.SURL")]
    [DataRow("/../l", "/a.txt")]
    [DataRow("/dir/..", "/a.txt")]
    [DataRow("l", "/a.txt")]
    [DataRow("/", "/a.txt")]
    [DataRow("", "/a.txt")]
    [DataRow("/.surl/l", "/a.txt")]
    [DataRow("/.surl/hidden-share-names", "/a.txt")]
    [DataRow("/.surl/hidden-share-names/..", "/a.txt")]
    public async Task LoadAndPersistLinksAsync_ATamperedFile_IsRefusedAndLeftAsItIs(string key, string target)
    {
        await AssertRefusedAsync(LinksFile(1, (key, target, 0)));
    }

    public static IEnumerable<object[]> MalformedFiles =>
    [
        ["no header", "not a link record file\n"u8.ToArray()],
        ["empty", Array.Empty<byte>()],
        ["no count", Header],
        ["too many", Bytes(Header, UInt32(ContentStore.MaxPeerLinks + 1))],
        ["truncated entry", Bytes(Header, UInt32(1), UInt32(6))],
        ["huge key length", Bytes(Header, UInt32(1), UInt32(uint.MaxValue))],
        ["no time", Bytes(Header, UInt32(1), Text("/l"), Text("/a.txt"), [0, 0, 0])],
        ["time below zero", LinksFile(1, ("/l", "/a.txt", -1))],
        ["time too late", LinksFile(1, ("/l", "/a.txt", long.MaxValue))],
        ["bytes left over", Bytes(LinksFile(0), [0])],
        ["out of order", LinksFile(2, ("/b", "/a", 0), ("/a", "/a", 0))],
        ["twice", LinksFile(2, ("/a", "/b", 0), ("/a", "/b", 0))],
        ["target too long", LinksFile(1, ("/l", "/" + new string('a', 4096), 0))],
        ["not UTF-8", Bytes(Header, UInt32(1), UInt32(2), [(byte)'/', 0xFF], Text("/a"), new byte[8])],
    ];

    [TestMethod]
    [DynamicData(nameof(MalformedFiles))]
    public async Task LoadAndPersistLinksAsync_AMalformedFile_IsRefusedAndLeftAsItIs(string what, byte[] bytes)
    {
        Assert.IsNotNull(what);
        await AssertRefusedAsync(bytes);
    }

    [TestMethod]
    public async Task LoadAndPersistLinksAsync_TheRootAsATargetAndAHiddenShareNamesKey_AreAccepted()
    {
        WriteLinksFile(LinksFile(2, ("/.surl/hidden-share-names/team/l", "/a.txt", 0), ("/r", "/", 0)));

        ContentStore store = await LoadedStoreAsync();

        Assert.AreEqual("/", store.ReadLinkForTheTest("/r"));
    }

    [TestMethod]
    public void Encode_ARecordThatWouldNotLoad_IsLeftOut()
    {
        var links = new Dictionary<string, ContentStore.PeerLink>(StringComparer.Ordinal)
        {
            ["/a:b/l"] = new("/a.txt", Made),
            ["/l"] = new("/a:b/x", Made),
            ["/m"] = new("/a.txt", Made),
        };

        CollectionAssert.AreEqual(LinksFile(1, ("/m", "/a.txt", Made.UtcTicks)), LinkRecordsFormat.Encode(links));
    }

    [TestMethod]
    public async Task LoadAndPersistLinksAsync_AFileThatCannotBeRead_IsRefused()
    {
        WriteLinksFile(LinksFile(0));
        var failing = new UnitTestFaultInjectingContentFileSystem(fileSystem) { OpenForReadFailure = new UnauthorizedAccessException("no") };
        ContentStore store = await StoreAsync(failing);

        var exception = await Assert.ThrowsExactlyAsync<LinkRecordsLoadException>(
            () => store.LoadAndPersistLinksAsync(TestContext.CancellationToken));

        Assert.AreEqual("The link records could not be read.", exception.Message);
        Assert.AreEqual(LinksPath, exception.FilePath);
    }

    [TestMethod]
    public async Task AWriteThatFails_KeepsTheLinkAndIsReportedWhenSaved()
    {
        var failing = new UnitTestFaultInjectingContentFileSystem(fileSystem);
        ContentStore store = await StoreAsync(failing);
        await store.LoadAndPersistLinksAsync(TestContext.CancellationToken);
        failing.MoveFailure = new IOException("disk full");
        failing.FailDelete = true;

        Assert.AreEqual(ContentLinkResult.Created, Link(store, "/l", "/a.txt"));
        var exception = Assert.ThrowsExactly<IOException>(store.SaveUnsavedLinks);

        Assert.AreEqual($"The link records file {LinksPath} could not be written.", exception.Message);
        Assert.AreSame(failing.MoveFailure, exception.InnerException);
        Assert.AreEqual("/a.txt", store.ReadLinkForTheTest("/l"));
        failing.MoveFailure = null;
        store.SaveUnsavedLinks();
        CollectionAssert.AreEqual(LinksFile(1, ("/l", "/a.txt", Made.UtcTicks)), ReadLinksFile());
    }

    private async Task AssertRefusedAsync(byte[] bytes)
    {
        WriteLinksFile(bytes);
        ContentStore store = await StoreAsync(fileSystem);

        var exception = await Assert.ThrowsExactlyAsync<LinkRecordsLoadException>(
            () => store.LoadAndPersistLinksAsync(TestContext.CancellationToken));

        Assert.AreEqual(LinksPath, exception.FilePath);
        Assert.AreEqual(ContentStore.MalformedLinkRecordsReason, exception.Message);
        Assert.IsNull(store.LinkRecordsPath);
        CollectionAssert.AreEqual(bytes, ReadLinksFile());
    }

    private static ContentPathMapping Map(ContentStore store, string path) =>
        store.MapRequestPathForCaller(path, ContentCaller.Anonymous("sftp"));

    private static ContentLinkResult Link(ContentStore store, string path, string target) =>
        store.CreateLink(Map(store, path), Encoding.UTF8.GetBytes(target));

    private async Task<ContentStore> LoadedStoreAsync()
    {
        ContentStore store = await StoreAsync(fileSystem);
        await store.LoadAndPersistLinksAsync(TestContext.CancellationToken);
        return store;
    }

    // /a.txt and /dir/b.txt under the root, made once.
    private async Task<ContentStore> StoreAsync(IContentFileSystem seam, ContentExposureOptions? options = null)
    {
        if (fileSystem.GetEntryKind(Path.Join(Root, "dir")) == ContentEntryKind.None)
        {
            fileSystem.CreateDirectory(Path.Join(Root, "dir"));
            foreach (string path in new[] { Path.Join(Root, "a.txt"), Path.Join(Root, "dir", "b.txt") })
            {
                await using Stream file = fileSystem.CreateFileForAsyncWrite(path);
                await file.WriteAsync("abc"u8.ToArray(), TestContext.CancellationToken);
            }
        }

        return new ContentStore(Root, seam, options ?? LinksOn) { LinkClock = new SettableTimeProvider(Made) };
    }

    private byte[] ReadLinksFile()
    {
        using Stream file = fileSystem.OpenFileForAsyncRead(LinksPath);
        using var bytes = new MemoryStream();
        file.CopyTo(bytes);
        return bytes.ToArray();
    }

    private void WriteLinksFile(byte[] bytes)
    {
        fileSystem.CreateDirectory(StateFolder);
        using Stream file = fileSystem.CreateFileForAsyncWrite(LinksPath);
        file.Write(bytes);
    }

    // The header, the count, then each link's key and target (length and UTF-8 bytes) and the UTC
    // ticks it was made at, big-endian.
    private static byte[] LinksFile(int count, params (string Key, string Target, long Ticks)[] entries) =>
        Bytes([
            Header,
            UInt32(count),
            .. entries.Select(entry => Bytes(Text(entry.Key), Text(entry.Target), Int64(entry.Ticks))),
        ]);

    private static byte[] Text(string text) => Bytes(UInt32(Encoding.UTF8.GetByteCount(text)), Encoding.UTF8.GetBytes(text));

    private static byte[] UInt32(long value) =>
        [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static byte[] Int64(long value) => Bytes(UInt32(value >> 32), UInt32(value));

    private static byte[] Bytes(params byte[][] parts) => [.. parts.SelectMany(part => part)];
}
