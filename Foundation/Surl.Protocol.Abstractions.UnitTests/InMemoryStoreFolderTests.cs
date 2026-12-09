using System.Text;

namespace Surl.Protocol.Abstractions;

/// <summary><see cref="InMemoryStoreFolder"/>, the <see cref="IStoreFolder"/> store tests use (ADR-0200).</summary>
[TestClass]
public sealed class InMemoryStoreFolderTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static async Task<string?> ReadTextAsync(IStoreFolder folder, string path, CancellationToken token)
    {
        await using var stream = await folder.OpenReadAsync(path, token);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync(token);
    }

    [TestMethod]
    public void Properties_AreNotDurableAndCarryTheDescription()
    {
        Assert.IsFalse(new InMemoryStoreFolder().IsDurable);
        Assert.AreEqual("memory", new InMemoryStoreFolder().Description);
        Assert.AreEqual("here", new InMemoryStoreFolder("here").Description);
    }

    [TestMethod]
    public async Task OpenReadAsync_MissingFile_ReturnsNull()
    {
        Assert.IsNull(await new InMemoryStoreFolder().OpenReadAsync("none.txt", Token));
    }

    [TestMethod]
    public async Task WriteReplacingAsync_NewFile_CanBeReadBack()
    {
        var folder = new InMemoryStoreFolder();
        await folder.WriteReplacingAsync("a/b.txt", Bytes("one"), Token);
        Assert.AreEqual("one", await ReadTextAsync(folder, "a/b.txt", Token));
    }

    [TestMethod]
    public async Task WriteReplacingAsync_ExistingFile_ReplacesItAndCopiesTheBytes()
    {
        var folder = new InMemoryStoreFolder();
        var bytes = Bytes("one");
        await folder.WriteReplacingAsync("f", bytes, Token);
        await folder.WriteReplacingAsync("f", Bytes("two"), Token);
        bytes[0] = (byte)'X';
        Assert.AreEqual("two", await ReadTextAsync(folder, "f", Token));
    }

    [TestMethod]
    public async Task WriteReplacingAsync_ThenCallerChangesBytes_StoredFileIsUnchanged()
    {
        var folder = new InMemoryStoreFolder();
        var bytes = Bytes("one");
        await folder.WriteReplacingAsync("f", bytes, Token);
        bytes[0] = (byte)'X';
        Assert.AreEqual("one", await ReadTextAsync(folder, "f", Token));
    }

    [TestMethod]
    public async Task DeleteAsync_ExistingAndMissingFile_RemovesOneAndIgnoresTheOther()
    {
        var folder = new InMemoryStoreFolder();
        await folder.WriteReplacingAsync("f", Bytes("x"), Token);
        await folder.DeleteAsync("f", Token);
        await folder.DeleteAsync("f", Token);
        Assert.IsNull(await folder.OpenReadAsync("f", Token));
    }

    [TestMethod]
    public async Task ListAsync_Root_ListsFilesAndSubfoldersOnceInOrdinalOrder()
    {
        var folder = new InMemoryStoreFolder();
        foreach (var path in new[] { "z.txt", "dir/b", "dir/a", "dir/sub/c", "B" })
        {
            await folder.WriteReplacingAsync(path, Bytes("x"), Token);
        }

        CollectionAssert.AreEqual(new[] { "B", "dir", "z.txt" }, (await folder.ListAsync("", Token)).ToArray());
        CollectionAssert.AreEqual(new[] { "a", "b", "sub" }, (await folder.ListAsync("dir", Token)).ToArray());
        Assert.AreEqual(0, (await folder.ListAsync("nothing", Token)).Count);
    }

    [TestMethod]
    public async Task ListAsync_FolderNameSharingAPrefixWithAFile_DoesNotListIt()
    {
        var folder = new InMemoryStoreFolder();
        await folder.WriteReplacingAsync("dirty", Bytes("x"), Token);
        Assert.AreEqual(0, (await folder.ListAsync("dir", Token)).Count);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/rooted")]
    [DataRow("a//b")]
    [DataRow("a/")]
    [DataRow(".")]
    [DataRow("a/../b")]
    [DataRow("..")]
    [DataRow("a\\b")]
    public async Task EveryMember_PathThatLeavesTheFolder_ThrowsArgumentException(string path)
    {
        var folder = new InMemoryStoreFolder();
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => folder.OpenReadAsync(path, Token));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => folder.WriteReplacingAsync(path, Bytes("x"), Token));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => folder.DeleteAsync(path, Token));
        if (path.Length > 0)
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => folder.ListAsync(path, Token));
        }
    }

    [TestMethod]
    public async Task EveryMember_NullPath_ThrowsArgumentNullException()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new InMemoryStoreFolder().OpenReadAsync(null!, Token));
    }
}
