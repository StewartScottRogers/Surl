using System.Text;
using Surl.Content;

namespace Surl.Composition.Stores;

[TestClass]
public sealed class ContentFileSystemStoreFolderTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly byte[] OneByte = [1];

    private CancellationToken Token => TestContext.CancellationToken;

    private static InMemoryContentFileSystem NewFileSystem(long maxTotalBytes = InMemoryContentFileSystem.DefaultMaxTotalBytes) =>
        new(TimeProvider.System, maxTotalBytes);

    private static ContentFileSystemStoreFolder NewFolder(InMemoryContentFileSystem fileSystem, bool isDurable = false) =>
        ContentFileSystemStoreFolder.ForStore(fileSystem, InMemoryContentFileSystem.RootPath, "mail", isDurable);

    private static string PathUnderSurl(params string[] segments) =>
        Path.Join([InMemoryContentFileSystem.RootPath, ".surl", .. segments]);

    private async Task<string?> ReadTextAsync(ContentFileSystemStoreFolder folder, string path)
    {
        await using var stream = await folder.OpenReadAsync(path, Token);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync(Token);
    }

    [TestMethod]
    public async Task WriteReplacingAsync_ThenOpenReadAsync_ReadsTheBytesBackUnderTheStoreFolder()
    {
        var fileSystem = NewFileSystem();
        var folder = NewFolder(fileSystem);

        await folder.WriteReplacingAsync("messages/one", Encoding.UTF8.GetBytes("hello"), Token);

        Assert.AreEqual("hello", await ReadTextAsync(folder, "messages/one"));
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(PathUnderSurl("mail", "messages", "one")));
    }

    [TestMethod]
    public async Task WriteReplacingAsync_OverAnExistingFile_ReplacesItAndLeavesNoTemporaryFile()
    {
        var fileSystem = NewFileSystem();
        var folder = NewFolder(fileSystem);
        await folder.WriteReplacingAsync("index", Encoding.UTF8.GetBytes("old"), Token);

        await folder.WriteReplacingAsync("index", Encoding.UTF8.GetBytes("new"), Token);

        Assert.AreEqual("new", await ReadTextAsync(folder, "index"));
        CollectionAssert.AreEqual(new[] { "index" }, (await folder.ListAsync("", Token)).ToArray());
    }

    [TestMethod]
    public async Task WriteReplacingAsync_ThatFails_LeavesTheTargetAsItWasAndNoTemporaryFile()
    {
        var fileSystem = NewFileSystem(maxTotalBytes: 4);
        var folder = NewFolder(fileSystem);
        await folder.WriteReplacingAsync("index", Encoding.UTF8.GetBytes("old"), Token);

        await Assert.ThrowsExactlyAsync<IOException>(async () =>
            await folder.WriteReplacingAsync("index", Encoding.UTF8.GetBytes("far too long"), Token));

        Assert.AreEqual("old", await ReadTextAsync(folder, "index"));
        CollectionAssert.AreEqual(new[] { "index" }, (await folder.ListAsync("", Token)).ToArray());
    }

    [TestMethod]
    public async Task OpenReadAsync_OfAMissingFileOrAFolder_ReturnsNull()
    {
        var folder = NewFolder(NewFileSystem());
        await folder.WriteReplacingAsync("messages/one", OneByte, Token);

        Assert.IsNull(await folder.OpenReadAsync("missing", Token));
        Assert.IsNull(await folder.OpenReadAsync("messages", Token));
    }

    [TestMethod]
    public async Task DeleteAsync_RemovesAFileAndIgnoresAMissingOne()
    {
        var folder = NewFolder(NewFileSystem());
        await folder.WriteReplacingAsync("index", OneByte, Token);

        await folder.DeleteAsync("index", Token);
        await folder.DeleteAsync("index", Token);

        Assert.IsNull(await folder.OpenReadAsync("index", Token));
    }

    [TestMethod]
    public async Task ListAsync_ReturnsTheNamesDirectlyInsideInOrdinalOrder()
    {
        var folder = NewFolder(NewFileSystem());
        await folder.WriteReplacingAsync("b", OneByte, Token);
        await folder.WriteReplacingAsync("B", OneByte, Token);
        await folder.WriteReplacingAsync("a", OneByte, Token);
        await folder.WriteReplacingAsync("sub/deep", OneByte, Token);

        CollectionAssert.AreEqual(new[] { "B", "a", "b", "sub" }, (await folder.ListAsync("", Token)).ToArray());
        CollectionAssert.AreEqual(new[] { "deep" }, (await folder.ListAsync("sub", Token)).ToArray());
    }

    [TestMethod]
    public async Task ListAsync_OfAMissingFolder_ReturnsNothing()
    {
        var folder = NewFolder(NewFileSystem());

        Assert.AreEqual(0, (await folder.ListAsync("", Token)).Count);
        Assert.AreEqual(0, (await folder.ListAsync("nowhere", Token)).Count);
    }

    [TestMethod]
    [DataRow("/absolute")]
    [DataRow("a//b")]
    [DataRow("a/")]
    [DataRow("")]
    [DataRow(".")]
    [DataRow("a/./b")]
    [DataRow("..")]
    [DataRow("a/../b")]
    [DataRow("a\\b")]
    [DataRow("C:/x")]
    public async Task EveryMember_RefusesAPathThatCouldLeaveTheFolder_AndWritesNothing(string path)
    {
        var fileSystem = NewFileSystem();
        var folder = NewFolder(fileSystem);

        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await folder.OpenReadAsync(path, Token));
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await folder.WriteReplacingAsync(path, OneByte, Token));
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await folder.DeleteAsync(path, Token));
        if (path.Length > 0)
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await folder.ListAsync(path, Token));
        }

        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(PathUnderSurl()));
        Assert.AreEqual(0, fileSystem.TotalBytes);
    }

    [TestMethod]
    public async Task ForStateRoot_ReadsUnderSurlAndRefusesWritesAndDeletes()
    {
        var fileSystem = NewFileSystem();
        await NewFolder(fileSystem).WriteReplacingAsync("index", Encoding.UTF8.GetBytes("mail"), Token);
        var stateRoot = ContentFileSystemStoreFolder.ForStateRoot(fileSystem, InMemoryContentFileSystem.RootPath, isDurable: false);

        Assert.AreEqual("mail", await ReadTextAsync(stateRoot, "mail/index"));
        CollectionAssert.AreEqual(new[] { "mail" }, (await stateRoot.ListAsync("", Token)).ToArray());
        await Assert.ThrowsExactlyAsync<NotSupportedException>(async () => await stateRoot.WriteReplacingAsync("x", OneByte, Token));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(async () => await stateRoot.DeleteAsync("mail/index", Token));
        Assert.AreEqual("mail", await ReadTextAsync(stateRoot, "mail/index"));
    }

    [TestMethod]
    public void IsDurableAndDescription_ForTheInMemoryCase_AreNotDurableAndNameTheFolder()
    {
        var folder = NewFolder(NewFileSystem(), isDurable: false);

        Assert.IsFalse(folder.IsDurable);
        Assert.AreEqual(PathUnderSurl("mail"), folder.Description);
    }

    [TestMethod]
    public void IsDurableAndDescription_ForTheDiskCase_AreDurableAndNameTheFolder()
    {
        string dataDirectory = Path.Join(Path.GetTempPath(), "surl-data");

        var folder = ContentFileSystemStoreFolder.ForStore(NewFileSystem(), dataDirectory, "bus", isDurable: true);
        var stateRoot = ContentFileSystemStoreFolder.ForStateRoot(NewFileSystem(), dataDirectory, isDurable: true);

        Assert.IsTrue(folder.IsDurable);
        Assert.AreEqual(Path.Join(dataDirectory, ".surl", "bus"), folder.Description);
        Assert.IsTrue(stateRoot.IsDurable);
        Assert.AreEqual(Path.Join(dataDirectory, ".surl"), stateRoot.Description);
    }

    [TestMethod]
    public void Factories_RefuseNullAndEmptyArguments()
    {
        var fileSystem = NewFileSystem();

        Assert.ThrowsExactly<ArgumentNullException>(() => ContentFileSystemStoreFolder.ForStore(null!, "d", "f", false));
        Assert.ThrowsExactly<ArgumentException>(() => ContentFileSystemStoreFolder.ForStore(fileSystem, "", "f", false));
        Assert.ThrowsExactly<ArgumentException>(() => ContentFileSystemStoreFolder.ForStore(fileSystem, "d", "", false));
        Assert.ThrowsExactly<ArgumentException>(() => ContentFileSystemStoreFolder.ForStore(fileSystem, "d", "..", false));
        Assert.ThrowsExactly<ArgumentException>(() => ContentFileSystemStoreFolder.ForStore(fileSystem, "d", "a/../..", false));
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentFileSystemStoreFolder.ForStateRoot(null!, "d", false));
        Assert.ThrowsExactly<ArgumentException>(() => ContentFileSystemStoreFolder.ForStateRoot(fileSystem, "", false));
    }

    [TestMethod]
    public async Task OpenReadAsync_OfANullPath_Throws()
    {
        var folder = NewFolder(NewFileSystem());

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await folder.OpenReadAsync(null!, Token));
    }
}
