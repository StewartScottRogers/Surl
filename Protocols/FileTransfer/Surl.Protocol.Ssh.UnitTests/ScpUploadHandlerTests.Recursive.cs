using Surl.Content;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ssh.SftpTestPackets;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Protocol.Ssh;

// A recursive upload, scp -r -t (ADR-0199): the client's side is a byte script written by hand
// from the SCP protocol as OpenSSH's source mode speaks it - D, C and E lines, a \0 after each
// file's data, and nothing of a refused file or directory.
public sealed partial class ScpUploadHandlerTests
{
    [TestMethod]
    public async Task Recursive_Tree_IsWrittenAndEveryStepAcknowledged()
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);

        var run = await RunAsync(
            store,
            RecursiveSink("/tree/"),
            Ascii("D0755 0 ignored\n"),
            Ascii("C0644 3 one.txt\n"),
            Ascii("one"),
            [0],
            Ascii("D0755 0 sub\n"),
            Ascii("C0644 3 two.txt\n"),
            Ascii("two"),
            [0],
            Ascii("E\n"),
            Ascii("E\n"));

        Assert.AreEqual(0u, run.Exit);
        Assert.AreEqual(new string('\0', 9), run.Text);
        Assert.AreEqual("one", ReadFile(fileSystem, "tree", "one.txt"));
        Assert.AreEqual("two", ReadFile(fileSystem, "tree", "sub", "two.txt"));
        CollectionAssert.Contains(run.Notes, "SCP upload /tree/: recursive upload ended: 2 files received, 2 directories entered, 0 refused");
    }

    [TestMethod]
    public async Task Recursive_ReadOnlyFileInTheTree_IsPermissionDeniedAndItsSiblingsAreWritten()
    {
        var (store, fileSystem, marks) = StoreWithReadOnlyFile(Path.Join("dir", "ro.txt"));
        marks.IsMarked = false;
        await RunAsync(store, Sink("/dir"), Ascii("C0644 4 ro.txt\n"), Ascii("kept"));
        marks.IsMarked = true;

        var run = await RunAsync(
            store,
            RecursiveSink("/"),
            Ascii("D0755 0 dir\n"),
            Ascii("C0644 3 one.txt\n"),
            Ascii("one"),
            [0],
            Ascii("C0644 3 ro.txt\n"),
            Ascii("C0644 3 two.txt\n"),
            Ascii("two"),
            [0],
            Ascii("E\n"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\0\0\0\u0001scp: /dir/ro.txt: Permission denied\n\0\0\0", run.Text);
        Assert.AreEqual("one", ReadFile(fileSystem, "dir", "one.txt"));
        Assert.AreEqual("kept", ReadFile(fileSystem, "dir", "ro.txt"));
        Assert.AreEqual("two", ReadFile(fileSystem, "dir", "two.txt"));
        CollectionAssert.Contains(run.Notes, "SCP upload /: recursive upload ended: 2 files received, 1 directories entered, 1 refused");
    }

    [TestMethod]
    public async Task Recursive_WithoutAllowUploads_RefusesEveryEntryAndWritesNothing()
    {
        var (store, fileSystem) = StoreWithFileSystem(new());
        var before = RootNames(fileSystem);

        var run = await RunAsync(store, RecursiveSink("/"), Ascii("D0755 0 made\n"), Ascii("C0644 3 one.txt\n"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\u0001scp: /made: Permission denied\n\u0001scp: /one.txt: Permission denied\n", run.Text);
        CollectionAssert.AreEquivalent(before, RootNames(fileSystem));
    }

    [TestMethod]
    [DataRow("D0755 0 ..\n", "unexpected filename")]
    [DataRow("C0644 1 ..\n", "unexpected filename")]
    [DataRow("D0755 0 ../out\n", "unexpected filename")]
    [DataRow("D9 0 sub\n", "bad mode")]
    [DataRow("D0755 x sub\n", "bad size")]
    [DataRow("E\n", "unexpected E")]
    [DataRow("Ex\n", "unexpected line")]
    [DataRow("hello\n", "unexpected line")]
    [DataRow("\n", "unexpected line")]
    public async Task Recursive_MalformedLine_EndsWithAProtocolErrorAndWritesNothing(string line, string error)
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);
        var before = RootNames(fileSystem);

        var run = await RunAsync(store, RecursiveSink("/"), Ascii(line), Ascii("C0644 1 after.txt\n"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual($"\0\u0001scp: protocol error: {error}\n", run.Text);
        CollectionAssert.AreEquivalent(before, RootNames(fileSystem));
    }

    [TestMethod]
    [DataRow("D0755 0 ..\\..\\out\n", "/..\\..\\out", "No such file or directory")]
    [DataRow("C0644 1 ..\\..\\out\n", "/..\\..\\out", "No such file or directory")]
    [DataRow("D0755 0 .surl\n", "/.surl", "Permission denied")]
    [DataRow("D0755 0 .hidden\n", "/.hidden", "Permission denied")]
    [DataRow("D0755 0 a.txt\n", "/a.txt", "Not a directory")]
    [DataRow("C0644 1 dir\n", "/dir", "Is a directory")]
    public async Task Recursive_EntryTheStoreRefuses_IsAnsweredAndTheUploadGoesOn(string line, string target, string reason)
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);

        var run = await RunAsync(store, RecursiveSink("/"), Ascii(line), Ascii("C0644 2 after.txt\n"), Ascii("ok"), [0]);

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual($"\0\u0001scp: {SshLogText.Render(Ascii(target))}: {reason}\n\0\0", run.Text);
        Assert.AreEqual("ok", ReadFile(fileSystem, "after.txt"));
        Assert.AreEqual("lock\n", ReadFile(fileSystem, ".surl", "lock"));
    }

    [TestMethod]
    public async Task Recursive_PathClimbingAboveTheRoot_StaysInsideIt()
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);

        var run = await RunAsync(store, RecursiveSink("/../../.."), Ascii("D0755 0 in\n"), Ascii("C0644 2 x\n"), Ascii("in"), [0], Ascii("E\n"));

        Assert.AreEqual(0u, run.Exit);
        Assert.AreEqual("in", ReadFile(fileSystem, "in", "x"));
    }

    [TestMethod]
    public async Task Recursive_MissingDirectoryAboveTheTarget_IsNoSuchFileOrDirectory()
    {
        var run = await RunAsync(Store(Uploads, clock), RecursiveSink("/missing/tree"), Ascii("D0755 0 tree\n"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\u0001scp: /missing/tree: No such file or directory\n", run.Text);
    }

    [TestMethod]
    public async Task Recursive_WithDAndAPathThatIsNotADirectory_IsNotADirectory()
    {
        var run = await RunAsync(Store(Uploads, clock), RecursiveSink("/missing", targetIsDirectory: true), Ascii("D0755 0 tree\n"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\u0001scp: /missing: Not a directory\n", run.Text);
    }

    [TestMethod]
    public async Task Recursive_PastMaxFilesize_RefusesThatFileOnly()
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads with { MaxUploadBytes = 3 });

        var run = await RunAsync(store, RecursiveSink("/"), Ascii("C0644 4 big.txt\n"), Ascii("C0644 3 ok.txt\n"), Ascii("yes"), [0]);

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\u0001scp: /big.txt: File too large\n\0\0", run.Text);
        Assert.AreEqual("yes", ReadFile(fileSystem, "ok.txt"));
        CollectionAssert.DoesNotContain(RootNames(fileSystem), "big.txt");
    }

    [TestMethod]
    public async Task Recursive_DeeperThanTheLimit_RefusesTheDirectory()
    {
        var lines = Enumerable.Repeat("D0755 0 d\n", ScpUploadHandler.MaxDirectoryDepth + 1);

        var run = await RunAsync(Store(Uploads, clock), RecursiveSink("/"), Ascii(string.Concat(lines)));

        var deepest = string.Concat(Enumerable.Repeat("/d", ScpUploadHandler.MaxDirectoryDepth + 1));
        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual(new string('\0', ScpUploadHandler.MaxDirectoryDepth + 1) + $"\u0001scp: {deepest}: Too many levels of directories\n", run.Text);
        CollectionAssert.Contains(run.Notes, "SCP upload /: recursive upload ended: 0 files received, 64 directories entered, 1 refused, 64 directories not left");
    }

    [TestMethod]
    public async Task Recursive_TLinesWithP_SetTheTimesOfFilesAndOfDirectoriesOnLeaving()
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);

        var run = await RunAsync(
            store,
            RecursiveSink("/", preservesTimes: true),
            Ascii("T1790512496 0 1790512496 0\n"),
            Ascii("D0755 0 made\n"),
            Ascii("T1790512496 0 1790512496 0\n"),
            Ascii("C0644 2 f\n"),
            Ascii("hi"),
            [0],
            Ascii("E\n"));

        Assert.AreEqual(0u, run.Exit);
        Assert.AreEqual(WrittenAt, fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "made")));
        Assert.AreEqual(WrittenAt, fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "made", "f")));
    }

    [TestMethod]
    public async Task Recursive_TLineWithoutP_KeepsTheTimeOfWriting()
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);

        await RunAsync(store, RecursiveSink("/"), Ascii("T1790512496 0 1790512496 0\n"), Ascii("D0755 0 made\n"), Ascii("E\n"));

        Assert.AreEqual(clock.GetUtcNow(), fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "made")));
    }

    [TestMethod]
    public async Task Recursive_WithPButNoTLine_KeepsTheTimeOfWritingOfTheDirectory()
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);

        await RunAsync(store, RecursiveSink("/", preservesTimes: true), Ascii("D0755 0 made\n"), Ascii("E\n"));

        Assert.AreEqual(clock.GetUtcNow(), fileSystem.GetLastWriteTimeUtc(Path.Join(InMemoryContentFileSystem.RootPath, "made")));
    }

    [TestMethod]
    public async Task Recursive_NothingSent_EndsWithExitStatus0()
    {
        var run = await RunAsync(Store(Uploads, clock), RecursiveSink("/"));

        Assert.AreEqual(0u, run.Exit);
        Assert.AreEqual("\0", run.Text);
    }

    [TestMethod]
    public async Task Recursive_LinePastMaxLine_IsLineTooLong()
    {
        var limits = ExchangeLimits.Default with { MaxLineBytes = 8 };

        var run = await RunAsync(Store(Uploads, clock), RecursiveSink("/"), limits, Ascii("D0755 0 made\n"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\u0001scp: protocol error: line too long\n", run.Text);
    }

    [TestMethod]
    public async Task Recursive_DataEndsEarly_IsDiscardedAndTheCommandEnds()
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);
        var before = RootNames(fileSystem);

        var run = await RunAsync(store, RecursiveSink("/"), Ascii("C0644 5 new.txt\n"), Ascii("hel"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\0", run.Text);
        CollectionAssert.AreEquivalent(before, RootNames(fileSystem));
    }

    [TestMethod]
    public async Task Recursive_ByteOtherThanZeroAfterTheData_KeepsTheFileAndEndsTheCommand()
    {
        var (store, fileSystem) = StoreWithFileSystem(Uploads);

        var run = await RunAsync(store, RecursiveSink("/"), Ascii("C0644 2 new.txt\n"), Ascii("hi"), [1]);

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\0", run.Text);
        Assert.AreEqual("hi", ReadFile(fileSystem, "new.txt"));
    }

    [TestMethod]
    public async Task Recursive_FileMadeReadOnlyAfterTheCLine_IsWriteErrorAndTheUploadGoesOn()
    {
        var (store, fileSystem, marks) = StoreWithReadOnlyFile("a.txt");
        marks.IsMarked = false;
        var channel = new ActingChannel(
            new SftpTestChannel(Ascii("C0644 5 a.txt\n"), Ascii("hello"), [0], Ascii("C0644 2 new.txt\n"), Ascii("hi"), [0]),
            2,
            () => marks.IsMarked = true);

        var run = await RunAsync(store, RecursiveSink("/"), ExchangeLimits.Default, channel);

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\0\u0001scp: /a.txt: write error\n\0\0", run.Text);
        Assert.AreEqual("hello world\n", ReadFile(fileSystem, "a.txt"));
        Assert.AreEqual("hi", ReadFile(fileSystem, "new.txt"));
    }

    [TestMethod]
    public async Task Recursive_StoreFailsToWrite_EndsTheCommandWithWriteError()
    {
        var fileSystem = new UnitTestWriteFailingContentFileSystem(new InMemoryContentFileSystem(clock), new IOException("disk full"));
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads);

        var run = await RunAsync(store, RecursiveSink("/"), Ascii("C0644 5 new.txt\n"), Ascii("hello"), [0], Ascii("C0644 1 b\n"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual("\0\u0001scp: /new.txt: write error\n", run.Text);
    }

    [TestMethod]
    [DataRow("D0755 0 made\n", "\0\u0001scp: /made: write error\n")]
    [DataRow("T1 0 1 0\nD0755 0 dir\nE\n", "\0\0\0\u0001scp: /dir: write error\n")]
    public async Task Recursive_StoreFailsToChangeADirectory_EndsTheCommandWithWriteError(string lines, string sent)
    {
        var inner = new InMemoryContentFileSystem(clock);
        Store(Uploads, inner);
        var fileSystem = new UnitTestChangeFailingContentFileSystem(inner, new IOException("disk full"));
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads);

        var run = await RunAsync(store, RecursiveSink("/", preservesTimes: true), Ascii(lines), Ascii("C0644 1 after\n"));

        Assert.AreEqual(1u, run.Exit);
        Assert.AreEqual(sent, run.Text);
    }

    private static SshScpCommand RecursiveSink(string path, bool preservesTimes = false, bool targetIsDirectory = false) =>
        new(false, preservesTimes, targetIsDirectory, path, IsRecursive: true);
}
