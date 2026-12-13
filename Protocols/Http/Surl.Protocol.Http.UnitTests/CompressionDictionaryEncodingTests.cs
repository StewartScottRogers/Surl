using System.Security.Cryptography;
using Surl.Compression;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using static Surl.Protocol.Http.CompressionDictionaryCodingTests;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// <see cref="CompressionDictionaryHandler"/>'s codings and <c>Vary</c> (RFC 9842 sections 4, 5 and 6.2; ADR-0214 decisions 4 and 5):
/// <c>/dict.bin</c> is the dictionary of <c>/pages/*</c>, <c>/pages/page.html</c> the page.
/// </summary>
[TestClass]
public sealed class CompressionDictionaryEncodingTests
{
    private static readonly string DictionaryHash = ":" + Convert.ToBase64String(SHA256.HashData(Dictionary)) + ":";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AnswerAsync_DczOffered_AnswersTheEncodedFileWithItsLengthEncodingAndVary()
    {
        var answer = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)]);

        var body = Body(answer);
        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.AreEqual("dcz", Field(answer, "Content-Encoding"));
        Assert.AreEqual(body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(answer, "Content-Length"));
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(answer, "Vary"));
        Assert.AreEqual("\"tag-dcz\"", Field(answer, "ETag"));
        Assert.AreEqual("text/html", Field(answer, "Content-Type"));
        CollectionAssert.AreEqual(SHA256.HashData(Dictionary), body[8..40]);
        var decoded = ZstdFrameDecoder.Decode(body.AsSpan(40), Page.Length, Dictionary);
        CollectionAssert.AreEqual(Page, decoded.Output);
    }

    [TestMethod]
    public async Task AnswerAsync_DcbOnlyOffered_AnswersABrotliStreamThatDecodesWithTheDictionary()
    {
        var answer = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "gzip, dcb"), ("Available-Dictionary", DictionaryHash)]);

        var body = Body(answer);
        Assert.AreEqual("dcb", Field(answer, "Content-Encoding"));
        Assert.AreEqual("\"tag-dcb\"", Field(answer, "ETag"));
        var decoded = BrotliCompoundDictionaryDecoder.Decode(body.AsSpan(36), Page.Length, Dictionary);
        CollectionAssert.AreEqual(Page, decoded.Output);
    }

    [TestMethod]
    public async Task AnswerAsync_BothOfferedAtOneQuality_AnswersDcz()
    {
        var answer = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "dcb, dcz"), ("Available-Dictionary", DictionaryHash)]);

        Assert.AreEqual("dcz", Field(answer, "Content-Encoding"));
    }

    [TestMethod]
    public async Task AnswerAsync_ATagThatIsNotQuoted_IsLeftAlone()
    {
        var answer = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)], etag: "plain");

        Assert.AreEqual("plain", Field(answer, "ETag"));
        Assert.AreEqual("dcz", Field(answer, "Content-Encoding"));
    }

    [TestMethod]
    public async Task AnswerAsync_NoCodingOffered_ServesTheFileAsBeforeWithVary()
    {
        var answer = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "gzip"), ("Available-Dictionary", DictionaryHash)]);

        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(answer.Body);
        Assert.IsNull(Field(answer, "Content-Encoding"));
        Assert.AreEqual("\"tag\"", Field(answer, "ETag"));
        Assert.AreEqual(Page.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(answer, "Content-Length"));
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(answer, "Vary"));
    }

    [TestMethod]
    public async Task AnswerAsync_NoDictionaryNamed_ServesTheFileAsBeforeWithVary()
    {
        var withNone = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "dcz")]);
        var wrongHash = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "dcz"), ("Available-Dictionary", ":" + Convert.ToBase64String(new byte[32]) + ":")]);

        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(withNone.Body);
        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(wrongHash.Body);
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(wrongHash, "Vary"));
    }

    [TestMethod]
    public async Task AnswerAsync_ARangeOfTheFile_IsNotEncoded()
    {
        var answer = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)], range: ContentByteRange.Select(Page.Length, 0, 9));
        var tail = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)], range: ContentByteRange.Select(Page.Length, 5, Page.Length - 1));

        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(answer.Body);
        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(tail.Body);
        Assert.IsNull(Field(answer, "Content-Encoding"));
    }

    [TestMethod]
    public async Task AnswerAsync_AFilePastFourMebibytes_IsNotEncoded()
    {
        var answer = await AnswerAsync("GET", "/pages/big.bin", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)], page: "/pages/big.bin");

        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(answer.Body);
        Assert.IsNull(Field(answer, "Content-Encoding"));
    }

    [TestMethod]
    public async Task AnswerAsync_AFileOfExactlyFourMebibytes_IsEncoded()
    {
        var answer = await AnswerAsync("GET", "/pages/four.bin", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)], page: "/pages/four.bin");

        Assert.AreEqual("dcz", Field(answer, "Content-Encoding"));
    }

    [TestMethod]
    public async Task AnswerAsync_AnAnswerThatIsNotAFileOrIsEncodedAlready_IsNotEncoded()
    {
        var route = new HttpAnswer(HttpStatus.Ok, [new("Content-Type", "text/plain")], new HttpAnswerBody.Bytes(Page), false, false);
        var encoded = await AnswerAsync("GET", "/pages/page.html", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)], extraAnswerFields: [new("content-encoding", "gzip")]);

        var scripted = await Handler(new FixedHandler(route)).AnswerAsync(Request("GET", "/pages/x", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)]), TestContext.CancellationToken);

        Assert.AreSame(route.Body, scripted.Body);
        Assert.AreEqual("gzip", Field(encoded, "content-encoding"));
        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(encoded.Body);
    }

    [TestMethod]
    public async Task AnswerAsync_TheDictionarysOwnPath_IsNeverEncoded()
    {
        var answer = await AnswerAsync("GET", "/pages/dict.bin", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)], page: "/pages/dict.bin", dictionaryPath: "/pages/dict.bin");

        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(answer.Body);
        Assert.IsNotNull(Field(answer, "Use-As-Dictionary"));
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(answer, "Vary"));
    }

    [TestMethod]
    [DataRow("dcz")]
    [DataRow("dcb")]
    public async Task AnswerAsync_HeadOfACodedFile_GetsTheGetsHeadAndNoBody(string coding)
    {
        var fields = new[] { ("Accept-Encoding", coding), ("Available-Dictionary", DictionaryHash) };

        var head = await AnswerAsync("HEAD", "/pages/page.html", fields);
        var get = await AnswerAsync("GET", "/pages/page.html", fields);

        Assert.AreSame(HttpAnswerBody.None, head.Body);
        Assert.IsNull(head.HeadSource);
        CollectionAssert.AreEqual(get.Fields.ToArray(), head.Fields.ToArray());
        Assert.AreEqual(coding, Field(head, "Content-Encoding"));
        Assert.AreEqual(Body(get).Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(head, "Content-Length"));
        Assert.AreEqual("\"tag-" + coding + "\"", Field(head, "ETag"));
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(head, "Vary"));
    }

    [TestMethod]
    public async Task AnswerAsync_HeadWithNoCodingOffered_GetsVaryAndTheFilesOwnHead()
    {
        var answer = await AnswerAsync("HEAD", "/pages/page.html", [("Accept-Encoding", "gzip"), ("Available-Dictionary", DictionaryHash)]);

        Assert.IsNull(Field(answer, "Content-Encoding"));
        Assert.AreEqual("\"tag\"", Field(answer, "ETag"));
        Assert.AreEqual(Page.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(answer, "Content-Length"));
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(answer, "Vary"));
    }

    [TestMethod]
    public async Task AnswerAsync_NotModified_GetsVary()
    {
        var answer = await Handler(new FixedHandler(new HttpAnswer(new HttpStatus(304, "Not Modified"), [new("ETag", "\"tag\"")], HttpAnswerBody.None, false, false)))
            .AnswerAsync(Request("GET", "/pages/page.html", []), TestContext.CancellationToken);

        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(answer, "Vary"));
    }

    [TestMethod]
    public async Task AnswerAsync_NotModifiedOfTheDictionary_GetsVaryButNoMark()
    {
        var answer = await Handler(new FixedHandler(new HttpAnswer(new HttpStatus(304, "Not Modified"), [], HttpAnswerBody.None, false, false)), dictionaryPath: "/pages/dict.bin")
            .AnswerAsync(Request("GET", "/pages/dict.bin", []), TestContext.CancellationToken);

        Assert.IsNull(Field(answer, "Use-As-Dictionary"));
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(answer, "Vary"));
    }

    [TestMethod]
    public async Task AnswerAsync_PathOutsideEveryMatch_GetsNoVaryAndNoCoding()
    {
        var answer = await AnswerAsync("GET", "/other/page.html", [("Accept-Encoding", "dcz"), ("Available-Dictionary", DictionaryHash)], page: "/pages/page.html");

        Assert.IsNull(Field(answer, "Vary"));
        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(answer.Body);
    }

    [TestMethod]
    [DataRow("Accept-Encoding", "Accept-Encoding, Available-Dictionary")]
    [DataRow("Cookie", "Cookie, Accept-Encoding, Available-Dictionary")]
    [DataRow("accept-encoding, AVAILABLE-DICTIONARY", "accept-encoding, AVAILABLE-DICTIONARY")]
    [DataRow("*", "*")]
    [DataRow("Cookie, *", "Cookie, *")]
    public async Task AnswerAsync_ExistingVary_IsMergedWithoutDuplicates(string existing, string expected)
    {
        var answer = await AnswerAsync("GET", "/pages/page.html", [], extraAnswerFields: [new("Vary", existing)]);

        Assert.AreEqual(expected, Field(answer, "Vary"));
        Assert.AreEqual(1, answer.Fields.Count(field => field.Key == "Vary"));
    }

    [TestMethod]
    public async Task AnswerAsync_TwoVaryFields_CountsTokensOfBothAndWritesIntoTheFirst()
    {
        var answer = await AnswerAsync("GET", "/pages/page.html", [], extraAnswerFields: [new("Vary", "Cookie"), new("Vary", "Accept-Encoding")]);

        CollectionAssert.AreEqual(new[] { "Cookie, Available-Dictionary", "Accept-Encoding" }, answer.Fields.Where(field => field.Key == "Vary").Select(field => field.Value).ToArray());
    }

    [TestMethod]
    [DataRow("PUT")]
    [DataRow("POST")]
    public async Task AnswerAsync_OtherMethods_AreReturnedAsTheyAre(string method)
    {
        var inner = new FixedHandler(new HttpAnswer(HttpStatus.Ok, [], HttpAnswerBody.None, false, false));

        var answer = await Handler(inner).AnswerAsync(Request(method, "/pages/page.html", []), TestContext.CancellationToken);

        Assert.AreSame(inner.Answer, answer);
    }

    private async Task<HttpAnswer> AnswerAsync(
        string method,
        string target,
        (string Name, string Value)[] requestFields,
        string page = "/pages/page.html",
        string dictionaryPath = "/dict.bin",
        string etag = "\"tag\"",
        ContentByteRange? range = null,
        KeyValuePair<string, string>[]? extraAnswerFields = null)
    {
        var store = Store();
        var mapping = store.MapRequestPath(page);
        var length = store.GetFileStatus(mapping)!.Length;
        var served = range ?? ContentByteRange.WholeFile(length);
        List<KeyValuePair<string, string>> fields =
        [
            new("Server", "surl"),
            new("ETag", etag),
            new("Content-Type", "text/html"),
            new("Content-Length", served.ByteCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            .. extraAnswerFields ?? [],
        ];
        var file = new HttpAnswerBody.ContentFile(store, mapping, served);
        HttpAnswerBody body = method == "GET" ? file : HttpAnswerBody.None;
        var inner = new FixedHandler(new HttpAnswer(HttpStatus.Ok, fields, body, false, false, HeadSource: method == "HEAD" ? file : null));

        return await Handler(inner, dictionaryPath, store).AnswerAsync(Request(method, target, requestFields), TestContext.CancellationToken);
    }

    private static CompressionDictionaryHandler Handler(IHttpRequestHandler inner, string dictionaryPath = "/dict.bin", ContentStore? store = null)
    {
        store ??= Store();
        var rule = CompressionDictionaryRuleTests.Rule(dictionaryPath, "/pages/*", null, null);

        return new CompressionDictionaryHandler(inner, new CompressionDictionaryRules(store, [rule]));
    }

    private static ContentStore Store()
    {
        var fileSystem = new UnitTestInMemoryContentFileSystem()
            .AddDirectory(Root)
            .AddFile(Path.Join(Root, "dict.bin"), Dictionary, FileTime)
            .AddFile(Path.Join(Root, "pages", "dict.bin"), Dictionary, FileTime)
            .AddFile(Path.Join(Root, "pages", "page.html"), Page, FileTime)
            .AddFile(Path.Join(Root, "pages", "big.bin"), new byte[(4 * 1024 * 1024) + 1], FileTime)
            .AddFile(Path.Join(Root, "pages", "four.bin"), new byte[4 * 1024 * 1024], FileTime);

        return CompressionDictionaryRulesTests.Store(fileSystem);
    }

    private static HttpRequest Request(string method, string target, (string Name, string Value)[] fields) =>
        new(method, target, "127.0.0.1", [.. fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))], new CompressionDictionaryRulesTests.NoBody());

    private static byte[] Body(HttpAnswer answer) => [.. ((HttpAnswerBody.Bytes)answer.Body).Content.ToArray()];

    private static string? Field(HttpAnswer answer, string name) =>
        answer.Fields.Where(field => field.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(field => field.Value).FirstOrDefault();

    private sealed class FixedHandler(HttpAnswer answer) : IHttpRequestHandler
    {
        public HttpAnswer Answer { get; } = answer;

        public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken) => Task.FromResult(Answer);
    }
}
