using System.Text;
using Surl.Content;
using static Surl.HttpServing.HttpServingHarness;

namespace Surl.HttpServing;

/// <summary>
/// What <see cref="HttpAnswerBody.ContentFileParts.CopyToAsync"/> writes of a file body: never an
/// empty write, which over TLS would be a record with no data behind the response (AF-0017).
/// </summary>
[TestClass]
public sealed class HttpAnswerBodyTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly string Root = Path.Join(Path.GetTempPath(), "surl-body-tests");

    private static readonly string File = Path.Join(Root, "f");

    [TestMethod]
    public async Task CopyToAsync_OneRangeOfAFile_WritesNoEmptyPreambleOrEpilogue()
    {
        var store = Store("abcdef", out var mapping);
        var parts = HttpAnswerBody.ContentFileParts.Of(new HttpAnswerBody.ContentFile(store, mapping, ContentByteRange.WholeFile(6)));

        var writes = await CopyAsync(parts);

        CollectionAssert.AreEqual(new[] { "abcdef" }, writes);
    }

    [TestMethod]
    public async Task CopyToAsync_AnEmptyFile_WritesNothing()
    {
        var store = Store(string.Empty, out var mapping);
        var parts = HttpAnswerBody.ContentFileParts.Of(new HttpAnswerBody.ContentFile(store, mapping, ContentByteRange.WholeFile(0)));

        var writes = await CopyAsync(parts);

        Assert.IsEmpty(writes);
    }

    [TestMethod]
    public async Task CopyToAsync_PartsWithPreamblesAndAnEpilogue_WritesEachInOrder()
    {
        var store = Store("abcdef", out var mapping);
        var parts = new HttpAnswerBody.ContentFileParts(
            store,
            mapping,
            [new ContentFilePart(Ascii("p"), ContentByteRange.Select(6, 0, 1)), new ContentFilePart(Ascii("q"), ContentByteRange.Select(6, 4, 5))],
            Ascii("e"));

        var writes = await CopyAsync(parts);

        CollectionAssert.AreEqual(new[] { "p", "ab", "q", "ef", "e" }, writes);
    }

    private static ContentStore Store(string text, out ContentPathMapping mapping)
    {
        var fileSystem = new UnitTestInMemoryContentFileSystem()
            .AddDirectory(Root)
            .AddFile(File, Encoding.ASCII.GetBytes(text), Now);
        var store = new ContentStore(Root, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot);
        mapping = store.MapRequestPath("/f");

        return store;
    }

    // The text of every write the body makes, one entry a write.
    private async Task<List<string>> CopyAsync(HttpAnswerBody.ContentFileParts parts)
    {
        var writes = new List<string>();
        await using var destination = new ChunkWriterStream((piece, _) =>
        {
            writes.Add(Encoding.ASCII.GetString(piece.Span));

            return ValueTask.CompletedTask;
        });

        await parts.CopyToAsync(destination, TestContext.CancellationToken);

        return writes;
    }
}
