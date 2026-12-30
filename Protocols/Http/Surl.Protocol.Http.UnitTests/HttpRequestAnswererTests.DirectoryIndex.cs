using System.Globalization;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The directory index <c>--list-directories</c> turns on, and the redirect to a directory's trailing slash (ADR-0006, amendment 8).</summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string SubIndex =
        "<!DOCTYPE html>\n<html>\n<head>\n<meta charset=\"utf-8\">\n<title>Index</title>\n</head>\n<body>\n<ul>\n" +
        "<li><a href=\"a%20b.txt\">a b.txt</a></li>\n<li><a href=\"inner/\">inner/</a></li>\n" +
        "</ul>\n</body>\n</html>\n";

    private static UnitTestInMemoryContentFileSystem DirectoryFileSystem() => StandardFileSystem()
        .AddDirectory(Path.Join(Root, "sub"))
        .AddFile(Path.Join(Root, "sub", "a b.txt"), "x"u8.ToArray(), FileTime)
        .AddDirectory(Path.Join(Root, "sub", "inner"));

    private HttpRequestAnswerer DirectoryAnswerer(IContentFileSystem? fileSystem = null, ContentExposureOptions? exposure = null, RecordingExchangeLog? log = null, ClientHintVariantRules? rules = null)
    {
        var contentStore = new ContentStore(Root, fileSystem ?? DirectoryFileSystem(), exposure ?? ContentExposureOptions.ServeEverythingInsideTheRoot);

        return new HttpRequestAnswerer(
            Context(log ?? new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken),
            contentStore,
            new AnonymousAuthenticationPolicy().StartHttpConnection(null),
            clientHintVariants: rules);
    }

    private static string IndexText(HttpAnswer answer) => Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);

    private static KeyValuePair<string, string>[] IndexFields(string index) =>
    [
        Field("Date", Date),
        Field("Server", "surl"),
        Field("Content-Type", "text/html; charset=utf-8"),
        Field("Content-Length", Encoding.UTF8.GetByteCount(index).ToString(CultureInfo.InvariantCulture)),
    ];

    [TestMethod]
    [DataRow("/sub/")]
    [DataRow("/sub/?sort=name")]
    [DataRow("http://example.test/sub/")]
    public async Task AnswerAsync_GetOfADirectoryWithItsSlashUnderListDirectories_AnswersItsIndex(string target)
    {
        var answer = await DirectoryAnswerer().AnswerAsync(Request("GET", target), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        CollectionAssert.AreEqual(IndexFields(SubIndex), answer.Fields.ToArray());
        Assert.AreEqual(SubIndex, IndexText(answer));
        Assert.IsFalse(answer.IsRefusal);
        Assert.IsFalse(answer.LeavesRequestBodyUnread);
    }

    [TestMethod]
    public async Task AnswerAsync_HeadOfADirectoryUnderListDirectories_AnswersTheIndexFieldsAndNoBody()
    {
        var answer = await DirectoryAnswerer().AnswerAsync(Request("HEAD", "/sub/"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        CollectionAssert.AreEqual(IndexFields(SubIndex), answer.Fields.ToArray());
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
    }

    [TestMethod]
    public async Task AnswerAsync_GetOfTheRootUnderListDirectories_ListsItsFilesAndDirectories()
    {
        var answer = await DirectoryAnswerer().AnswerAsync(Request("GET", "/"), TestContext.CancellationToken);

        StringAssert.Contains(IndexText(answer), "<ul>\n<li><a href=\"file.txt\">file.txt</a></li>\n<li><a href=\"sub/\">sub/</a></li>\n</ul>", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("<script>&.txt", "%3Cscript%3E%26.txt", "&lt;script&gt;&amp;.txt")]
    [DataRow("say \"it's\".txt", "say%20%22it%27s%22.txt", "say &quot;it&#39;s&quot;.txt")]
    [DataRow("100% #1?.txt", "100%25%20%231%3F.txt", "100% #1?.txt")]
    [DataRow("caf\u00e9.txt", "caf%C3%A9.txt", "caf\u00e9.txt")]
    public async Task AnswerAsync_IndexOfAnUntrustedName_EscapesItInTheLinkAndItsText(string name, string link, string text)
    {
        var fileSystem = StandardFileSystem().AddDirectory(Path.Join(Root, "sub")).AddFile(Path.Join(Root, "sub", name), "x"u8.ToArray(), FileTime);

        var answer = await DirectoryAnswerer(fileSystem).AnswerAsync(Request("GET", "/sub/"), TestContext.CancellationToken);

        StringAssert.Contains(IndexText(answer), $"<li><a href=\"{link}\">{text}</a></li>\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task AnswerAsync_IndexWithDotFilesHidden_LeavesThemOut()
    {
        var fileSystem = DirectoryFileSystem().AddFile(Path.Join(Root, "sub", ".secret"), "x"u8.ToArray(), FileTime);
        var exposure = ContentExposureOptions.ServeEverythingInsideTheRoot with { ServeDotFiles = false };

        var answer = await DirectoryAnswerer(fileSystem, exposure).AnswerAsync(Request("GET", "/sub/"), TestContext.CancellationToken);

        Assert.AreEqual(SubIndex, IndexText(answer));
    }

    [TestMethod]
    [DataRow("/sub", "sub/")]
    [DataRow("/sub?x=1", "sub/")]
    [DataRow("/sub/inner", "inner/")]
    [DataRow("/two%20words", "two%20words/")]
    [DataRow("/two words", "two%20words/")]
    [DataRow("http://example.test/sub", "sub/")]
    public async Task AnswerAsync_DirectoryNamedWithoutItsSlash_RedirectsToItWithTheSlash(string target, string location)
    {
        var fileSystem = DirectoryFileSystem().AddDirectory(Path.Join(Root, "two words"));

        var answer = await DirectoryAnswerer(fileSystem).AnswerAsync(Request("GET", target), TestContext.CancellationToken);

        Assert.AreEqual(301, answer.Status.Code);
        CollectionAssert.AreEqual(
            new[] { Field("Date", Date), Field("Server", "surl"), Field("Location", location), Field("Content-Length", "0") },
            answer.Fields.ToArray());
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
        Assert.IsFalse(answer.IsRefusal);
    }

    [TestMethod]
    [DataRow("/")]
    [DataRow("/sub")]
    [DataRow("/sub/")]
    public async Task AnswerAsync_DirectoryWithoutListDirectories_Is404(string target)
    {
        var exposure = ContentExposureOptions.ServeEverythingInsideTheRoot with { ListDirectories = false };

        var answer = await DirectoryAnswerer(exposure: exposure).AnswerAsync(Request("GET", target), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.NotFound, answer.Status);
        AssertErrorText(answer, "404 Not Found");
    }

    [TestMethod]
    public async Task AnswerAsync_DirectoryThatCannotBeRead_Is404AndTheLogSaysWhy()
    {
        var sub = Path.Join(Root, "sub");
        var fileSystem = new UnitTestUnlistableContentFileSystem(DirectoryFileSystem(), sub, new UnauthorizedAccessException("denied here"));
        var log = new RecordingExchangeLog();

        var answer = await DirectoryAnswerer(fileSystem, log: log).AnswerAsync(Request("GET", "/sub/"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.NotFound, answer.Status);
        CollectionAssert.Contains(log.Notes.ToArray(), $"{sub} could not be listed (UnauthorizedAccessException: denied here)");
    }

    [TestMethod]
    public async Task AnswerAsync_DirectoryGoneBeforeItIsListed_Is404()
    {
        var fileSystem = new UnitTestUnlistableContentFileSystem(DirectoryFileSystem(), Path.Join(Root, "sub"), failure: null);

        var answer = await DirectoryAnswerer(fileSystem).AnswerAsync(Request("GET", "/sub/"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.NotFound, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ARulesFileThatIsADirectory_Is404()
    {
        var rules = new ClientHintVariantRules([new ClientHintVariantRule("/file.txt", "Sec-CH-UA-Mobile", "?1", "sub")]);

        var answer = await DirectoryAnswerer(rules: rules).AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.NotFound, answer.Status);
    }
}
