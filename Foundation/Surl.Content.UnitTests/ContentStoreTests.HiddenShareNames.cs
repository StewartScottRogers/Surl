using Surl.Protocol.Abstractions;

namespace Surl.Content;

public sealed partial class ContentStoreTests
{
    // The share is "team"; "nothing" is a name neither the root nor a share holds. A caller denied
    // the share must get the same answers for both (ADR-0194).
    private const string HiddenName = "team";

    private const string MissingName = "nothing";

    [TestMethod]
    [DataRow("none")]
    [DataRow("file")]
    [DataRow("folder")]
    public async Task OpenUploadAsync_TheBareNameOfAShareTheCallerMayNotRead_AnswersAsAMissingNameDoes(string rootNamesake)
    {
        (ContentStore store, InMemoryContentFileSystem rootFiles, InMemoryContentFileSystem shareFiles) = StoreHidingTeam(rootNamesake);

        ContentUploadOpeningOutcome hidden = await store.OpenUploadAsync(store.MapRequestPathForCaller($"/{HiddenName}", Bob), CreateOrTruncate, CancellationToken.None);
        ContentUploadOpeningOutcome missing = await store.OpenUploadAsync(store.MapRequestPathForCaller($"/{MissingName}", Bob), CreateOrTruncate, CancellationToken.None);

        Assert.AreEqual(ContentUploadOpeningResult.Opened, missing.Result);
        Assert.AreEqual(missing.Result, hidden.Result);
        foreach (ContentUploadOpeningOutcome outcome in new[] { hidden, missing })
        {
            await using ContentUploadSession session = outcome.Session!;
            await session.WriteAtAsync(0, "outsider"u8.ToArray(), CancellationToken.None);
            Assert.AreEqual(ContentUploadResult.Written, await session.CommitAsync(CancellationToken.None));
        }

        AssertTeamIsUntouched(rootFiles, shareFiles, rootNamesake);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("file")]
    [DataRow("folder")]
    public async Task WriteAndAppendUploadAsync_TheBareNameOfAShareTheCallerMayNotRead_AnswerAsAMissingNameDoes(string rootNamesake)
    {
        (ContentStore store, InMemoryContentFileSystem rootFiles, InMemoryContentFileSystem shareFiles) = StoreHidingTeam(rootNamesake);

        foreach (string name in new[] { HiddenName, MissingName })
        {
            ContentPathMapping mapping = store.MapRequestPathForCaller($"/{name}", Bob);
            Assert.AreEqual(ContentEntryKind.None, mapping.EntryKind);
            Assert.AreEqual(ContentUploadResult.Written, await store.WriteUploadAsync(mapping, Bytes("one"), CancellationToken.None));
            Assert.AreEqual(ContentUploadResult.Written, await store.AppendUploadAsync(mapping, Bytes("two"), CancellationToken.None));
            Assert.AreEqual("onetwo", await ReadAsync(store, store.MapRequestPathForCaller($"/{name}", Bob)));
            CollectionAssert.Contains(CallerRootListingNames(store, Bob), name);
            Assert.AreEqual(ContentChangeResult.Done, store.DeleteFile(store.MapRequestPathForCaller($"/{name}", Bob)));
            CollectionAssert.DoesNotContain(CallerRootListingNames(store, Bob), name);
        }

        AssertTeamIsUntouched(rootFiles, shareFiles, rootNamesake);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("file")]
    [DataRow("folder")]
    public async Task CreateDirectory_TheBareNameOfAShareTheCallerMayNotRead_MakesAFolderAsAMissingNameDoes(string rootNamesake)
    {
        (ContentStore store, InMemoryContentFileSystem rootFiles, InMemoryContentFileSystem shareFiles) = StoreHidingTeam(rootNamesake);

        foreach (string name in new[] { HiddenName, MissingName })
        {
            Assert.AreEqual(ContentChangeResult.Done, store.CreateDirectory(store.MapRequestPathForCaller($"/{name}", Bob)));
            Assert.AreEqual(ContentChangeResult.Exists, store.CreateDirectory(store.MapRequestPathForCaller($"/{name}", Bob)));
            Assert.AreEqual(ContentUploadResult.Written, await store.WriteUploadAsync(store.MapRequestPathForCaller($"/{name}/in.txt", Bob), Bytes("in"), CancellationToken.None));
            CollectionAssert.AreEqual(
                new[] { "in.txt" },
                store.ListDirectory(store.MapRequestPathForCaller($"/{name}", Bob), CancellationToken.None).Entries.Select(entry => entry.Name).ToArray());
            Assert.AreEqual(ContentChangeResult.NotEmpty, store.RemoveEmptyDirectory(store.MapRequestPathForCaller($"/{name}", Bob)));
            Assert.AreEqual(ContentChangeResult.Done, store.DeleteFile(store.MapRequestPathForCaller($"/{name}/in.txt", Bob)));
            Assert.AreEqual(ContentChangeResult.Done, store.RemoveEmptyDirectory(store.MapRequestPathForCaller($"/{name}", Bob)));
        }

        AssertTeamIsUntouched(rootFiles, shareFiles, rootNamesake);
    }

    [TestMethod]
    [DataRow("none", true)]
    [DataRow("file", true)]
    [DataRow("folder", true)]
    [DataRow("none", false)]
    [DataRow("file", false)]
    public void Rename_OntoAndFromTheBareNameOfAShareTheCallerMayNotRead_IsDoneAsForAMissingName(string rootNamesake, bool replacing)
    {
        (ContentStore store, InMemoryContentFileSystem rootFiles, InMemoryContentFileSystem shareFiles) = StoreHidingTeam(rootNamesake);

        foreach (string name in new[] { HiddenName, MissingName })
        {
            ContentPathMapping source = store.MapRequestPathForCaller("/a.txt", Bob);
            ContentPathMapping destination = store.MapRequestPathForCaller($"/{name}", Bob);
            Assert.AreEqual(
                ContentChangeResult.Done,
                replacing ? store.RenameEntry(source, destination) : store.RenameEntryWithoutReplacing(source, destination));
            Assert.AreEqual(ContentEntryKind.File, store.MapRequestPathForCaller($"/{name}", Bob).EntryKind);
            Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(store.MapRequestPathForCaller($"/{name}", Bob), store.MapRequestPathForCaller("/a.txt", Bob)));
        }

        AssertTeamIsUntouched(rootFiles, shareFiles, rootNamesake);
    }

    [TestMethod]
    public void RenameEntry_ARootFolderOntoTheBareNameOfAHiddenShare_MovesItAsOntoAMissingName()
    {
        (ContentStore store, InMemoryContentFileSystem rootFiles, InMemoryContentFileSystem shareFiles) = StoreHidingTeam("none");
        Assert.AreEqual(ContentChangeResult.Done, store.CreateDirectory(store.MapRequestPathForCaller("/docs", Bob)));

        foreach (string name in new[] { HiddenName, MissingName })
        {
            Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(store.MapRequestPathForCaller("/docs", Bob), store.MapRequestPathForCaller($"/{name}", Bob)));
            Assert.AreEqual(ContentChangeResult.Done, store.RenameEntry(store.MapRequestPathForCaller($"/{name}", Bob), store.MapRequestPathForCaller("/docs", Bob)));
        }

        AssertTeamIsUntouched(rootFiles, shareFiles, "none");
    }

    [TestMethod]
    public void RenameEntry_FromTheBareNameOfAHiddenShareIntoAShare_IsNotPermittedAsFromARootName()
    {
        var other = new ContentShare("open", MemoryRoot, MemoryWith());
        ContentStore store = StoreWith(MemoryWith(), GrantedShare(MemoryWith(), ("alice", ContentShareAccess.ReadWrite)), other);
        Assert.AreEqual(ContentChangeResult.Done, store.CreateDirectory(store.MapRequestPathForCaller("/team", Bob)));

        ContentChangeResult result = store.RenameEntry(store.MapRequestPathForCaller("/team", Bob), store.MapRequestPathForCaller("/open/moved", Bob));

        Assert.AreEqual(ContentChangeResult.NotPermitted, result);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("folder")]
    public async Task EveryWrite_BelowTheNameOfAHiddenShare_AnswersAsBelowAMissingName(string rootNamesake)
    {
        (ContentStore store, InMemoryContentFileSystem rootFiles, InMemoryContentFileSystem shareFiles) = StoreHidingTeam(rootNamesake);

        foreach (string name in new[] { HiddenName, MissingName })
        {
            ContentPathMapping below = store.MapRequestPathForCaller($"/{name}/doc.txt", Bob);
            Assert.AreEqual(ContentUploadOpeningResult.NoSuchDirectory, (await store.OpenUploadAsync(below, CreateOrTruncate, CancellationToken.None)).Result);
            Assert.AreEqual(ContentUploadResult.NotPermitted, await store.WriteUploadAsync(below, Bytes("x"), CancellationToken.None));
            Assert.AreEqual(ContentChangeResult.NoSuchDirectory, store.CreateDirectory(below));
            Assert.AreEqual(ContentChangeResult.NoSuchDirectory, store.RenameEntry(store.MapRequestPathForCaller("/a.txt", Bob), below));
            Assert.AreEqual(ContentChangeResult.Absent, store.DeleteFile(below));
            Assert.AreEqual(ContentChangeResult.Absent, store.SetLastWriteTime(below, DateTimeOffset.UnixEpoch));
        }

        AssertTeamIsUntouched(rootFiles, shareFiles, rootNamesake);
    }

    [TestMethod]
    public async Task WhatAnOutsiderWritesAtTheNameOfAHiddenShare_IsSeenByOutsidersAndNeverByACallerWhoReadsTheShare()
    {
        (ContentStore store, _, _) = StoreHidingTeam("none");

        await store.WriteUploadAsync(store.MapRequestPathForCaller("/team", Bob), Bytes("outsider"), CancellationToken.None);

        Assert.AreEqual("outsider", await ReadAsync(store, store.MapRequestPathForCaller("/team", Carol)));
        Assert.AreEqual(ContentEntryKind.Directory, store.MapRequestPathForCaller("/team", Alice).EntryKind);
        Assert.AreEqual(ContentEntryKind.Directory, store.MapRequestPathForTheTest("/team").EntryKind);
        Assert.AreEqual(ContentEntryKind.None, store.MapRequestPathForCaller("/.surl/hidden-share-names/team", Bob).EntryKind);
        CollectionAssert.AreEqual(new[] { "a.txt", "team" }, CallerRootListingNames(store, Bob));
        CollectionAssert.AreEqual(new[] { "a.txt", "team" }, CallerRootListingNames(store, Alice));
    }

    [TestMethod]
    public async Task WriteUploadAsync_AtTheNameOfAShareTheSchemeExcludes_PublishesTheRequestPath()
    {
        var events = new RecordingSurlEventPublisher();
        var store = new ContentStore(MemoryRoot, MemoryWith(), UploadsAndListingsOn, [FtpAndHttpShare(MemoryWith())], [], events);

        ContentUploadResult result = await store.WriteUploadAsync(store.MapRequestPathForScheme("/team", "sftp"), Bytes("x"), CancellationToken.None);

        Assert.AreEqual(ContentUploadResult.Written, result);
        Assert.AreEqual("/team", events.Events.OfType<StoreChangedEvent>().Single().Name);
    }

    [TestMethod]
    public async Task AWriteAtTheNameOfAHiddenShare_WithUploadsOff_MakesNothing()
    {
        InMemoryContentFileSystem rootFiles = MemoryWith();
        var store = new ContentStore(MemoryRoot, rootFiles, new ContentExposureOptions(), [GrantedShare(MemoryWith(), ("alice", ContentShareAccess.Read))], []);
        ContentPathMapping mapping = store.MapRequestPathForCaller("/team", Bob);

        Assert.AreEqual(ContentUploadResult.NotPermitted, await store.WriteUploadAsync(mapping, Bytes("x"), CancellationToken.None));
        Assert.AreEqual(ContentUploadOpeningResult.NotPermitted, (await store.OpenUploadAsync(mapping, CreateOrTruncate, CancellationToken.None)).Result);
        Assert.AreEqual(ContentChangeResult.NotPermitted, store.CreateDirectory(mapping));
        Assert.AreEqual(ContentEntryKind.None, rootFiles.GetEntryKind(Path.Join(MemoryRoot, ".surl")));
    }

    [TestMethod]
    public async Task RemoveAbandonedUploadFiles_AnOldTemporaryFileAtTheNameOfAHiddenShare_IsRemoved()
    {
        (ContentStore store, InMemoryContentFileSystem rootFiles, _) = StoreHidingTeam("none");
        Assert.AreEqual(ContentChangeResult.Done, store.CreateDirectory(store.MapRequestPathForCaller("/team", Bob)));
        string abandoned = Path.Join(MemoryRoot, ".surl", "hidden-share-names", "team", $".surl-upload-{Guid.Empty:N}");
        await using (Stream written = rootFiles.CreateFileForAsyncWrite(abandoned))
        {
            await written.WriteAsync("x"u8.ToArray());
        }

        rootFiles.SetLastWriteTimeUtc(abandoned, DateTimeOffset.UnixEpoch);

        Assert.AreEqual(1, store.RemoveAbandonedUploadFiles(TimeProvider.System));
        Assert.AreEqual(ContentEntryKind.None, rootFiles.GetEntryKind(abandoned));
    }

    [TestMethod]
    [DataRow("bob")]
    [DataRow("alice")]
    public async Task ADifferentlyCasedShareName_OnACaseInsensitiveDisk_NeverReadsListsOrChangesTheRootEntryTheShareShadows(string account)
    {
        InMemoryContentFileSystem rootFiles = MemoryWith(("a.txt", "a"), ("team", "shadowed"), ("Folder/", ""));
        InMemoryContentFileSystem shareFiles = MemoryWith(("doc.txt", "secret"));
        ContentStore store = StoreWith(
            new UnitTestCaseInsensitiveContentFileSystem(rootFiles),
            GrantedShare(shareFiles, ("alice", ContentShareAccess.ReadWrite)));
        ContentCaller caller = ContentCaller.ForAccount(account, "sftp");
        ContentPathMapping upper = store.MapRequestPathForCaller("/TEAM", caller);
        ContentPathMapping missing = store.MapRequestPathForCaller("/NOTHING", caller);

        Assert.AreEqual(ContentEntryKind.None, upper.EntryKind);
        Assert.AreEqual(missing.EntryKind, upper.EntryKind);
        Assert.AreEqual(ContentEntryKind.None, store.GetEntryKind(upper));
        Assert.AreEqual(ContentUploadResult.Written, await store.WriteUploadAsync(upper, Bytes("outsider"), CancellationToken.None));
        Assert.AreEqual("outsider", await ReadAsync(store, store.MapRequestPathForCaller("/TEAM", caller)));
        Assert.AreEqual(ContentChangeResult.Done, store.DeleteFile(store.MapRequestPathForCaller("/TEAM", caller)));
        Assert.AreEqual("shadowed", TextAt(rootFiles, "team"));
        Assert.AreEqual("secret", TextAt(shareFiles, "doc.txt"));
        CollectionAssert.DoesNotContain(CallerRootListingNames(store, caller), "TEAM");
    }

    // Bob has no grant in "team". The root holds a.txt and, as asked, an entry of the share's name.
    private static (ContentStore Store, InMemoryContentFileSystem RootFiles, InMemoryContentFileSystem ShareFiles) StoreHidingTeam(string rootNamesake)
    {
        InMemoryContentFileSystem rootFiles = rootNamesake switch
        {
            "file" => MemoryWith(("a.txt", "a"), ("team", "shadowed")),
            "folder" => MemoryWith(("a.txt", "a"), ("team/doc.txt", "shadowed")),
            _ => MemoryWith(("a.txt", "a")),
        };
        InMemoryContentFileSystem shareFiles = MemoryWith(("doc.txt", "secret"));
        return (StoreWith(rootFiles, GrantedShare(shareFiles, ("alice", ContentShareAccess.ReadWrite))), rootFiles, shareFiles);
    }

    private static void AssertTeamIsUntouched(InMemoryContentFileSystem rootFiles, InMemoryContentFileSystem shareFiles, string rootNamesake)
    {
        CollectionAssert.AreEqual(new[] { "doc.txt" }, shareFiles.EnumerateDirectoryEntryNames(MemoryRoot).ToArray());
        Assert.AreEqual("secret", TextAt(shareFiles, "doc.txt"));
        string namesake = Path.Join(MemoryRoot, "team");
        switch (rootNamesake)
        {
            case "file":
                Assert.AreEqual("shadowed", TextAt(rootFiles, "team"));
                break;
            case "folder":
                CollectionAssert.AreEqual(new[] { "doc.txt" }, rootFiles.EnumerateDirectoryEntryNames(namesake).ToArray());
                Assert.AreEqual("shadowed", TextAt(rootFiles, Path.Join("team", "doc.txt")));
                break;
            default:
                Assert.AreEqual(ContentEntryKind.None, rootFiles.GetEntryKind(namesake));
                break;
        }
    }

    private static string TextAt(InMemoryContentFileSystem files, string relativePath)
    {
        using var reader = new StreamReader(files.OpenFileForAsyncRead(Path.Join(MemoryRoot, relativePath)));
        return reader.ReadToEnd();
    }
}
