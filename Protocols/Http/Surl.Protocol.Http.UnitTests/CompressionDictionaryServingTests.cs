using System.Security.Cryptography;
using System.Text;
using Surl.Compression;
using Surl.Content;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// <c>Use-As-Dictionary</c> on the answer to a dictionary's path over HTTP/1.1, HTTP/2 and HTTP/3 (ADR-0214 decision 3), with
/// <c>file.txt</c> of the standard store as the dictionary, and every answer as before when no dictionary is configured.
/// </summary>
[TestClass]
public sealed class CompressionDictionaryServingTests
{
    private const string Marked = "match=\"/*\"";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_Http1_MarksTheDictionarysAnswerAndKeepsItsBody()
    {
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n")));

        await Server(withDictionary: true).ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.Contains(written, "Use-As-Dictionary: " + Marked + "\r\n", StringComparison.Ordinal);
        StringAssert.EndsWith(written, "\r\n\r\n" + FileBody, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_Http1WithNoDictionary_AnswersAsBefore()
    {
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n");
        var plain = new InMemoryConnection(RecordedFixture.Whole(request));

        await Server(withDictionary: false).ServeAsync(plain, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        Assert.DoesNotContain("Use-As-Dictionary", Encoding.Latin1.GetString(plain.WrittenBytes), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_Http2_MarksTheDictionarysAnswerLowerCased()
    {
        var connection = new InMemoryConnection(RecordedFixture.Whole(RecordedFixture.ReadRequestBytes("h2-prior-knowledge-get-file")));

        await Server(withDictionary: true).ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual(Marked, response.Fields.Single(field => field.Name == "use-as-dictionary").Value);
    }

    [TestMethod]
    public async Task ServeAsync_Http3_MarksTheDictionarysAnswerLowerCased()
    {
        using var client = new Http3TestClient
        {
            ProtocolServerPolicy = new AnonymousAuthenticationPolicy(),
            CompressionDictionaries = store => Rules(store),
        };
        await client.StartAsync(TestContext.CancellationToken);

        client.Send(0, client.Request("GET", "/file.txt"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.IsTrue(response.RegularFields.Contains("use-as-dictionary: " + Marked));
    }

    [TestMethod]
    public async Task ServeAsync_Http3WithNoDictionary_AnswersAsBefore()
    {
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy() };
        await client.StartAsync(TestContext.CancellationToken);

        client.Send(0, client.Request("GET", "/file.txt"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        Assert.DoesNotContain("use-as-dictionary: " + Marked, client.Response(0).RegularFields);
    }

    [TestMethod]
    public async Task ServeAsync_Http1DczOffered_AnswersTheEncodedFileWithItsContentLength()
    {
        var request = $"GET /page.html HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAccept-Encoding: dcz\r\nAvailable-Dictionary: {DictionaryHash}\r\n\r\n";
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii(request)));

        await PagesServer().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = connection.WrittenBytes;
        var headEnd = Encoding.Latin1.GetString(written).IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
        var head = Encoding.Latin1.GetString(written, 0, headEnd);
        var body = written[headEnd..];
        StringAssert.Contains(head, "Content-Encoding: dcz\r\n", StringComparison.Ordinal);
        StringAssert.Contains(head, "Vary: Accept-Encoding, Available-Dictionary\r\n", StringComparison.Ordinal);
        StringAssert.Contains(head, $"Content-Length: {body.Length}\r\n", StringComparison.Ordinal);
        CollectionAssert.AreEqual(CompressionDictionaryCodingTests.Page, ZstdFrameDecoder.Decode(body.AsSpan(40), CompressionDictionaryCodingTests.Page.Length, CompressionDictionaryCodingTests.Dictionary).Output);
    }

    [TestMethod]
    public async Task ServeAsync_Http2DczOffered_CarriesTheSameBody()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(
            Http2TestClient.Start(),
            client.Get(1, "/page.html", true, ("accept-encoding", "dcz"), ("available-dictionary", DictionaryHash)));
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));

        await PagesServer().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("dcz", response.Fields.Single(field => field.Name == "content-encoding").Value);
        Assert.AreEqual(response.Body.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), response.Fields.Single(field => field.Name == "content-length").Value);
        CollectionAssert.AreEqual(CompressionDictionaryCodingTests.Page, ZstdFrameDecoder.Decode(response.Body.ToArray().AsSpan(40), CompressionDictionaryCodingTests.Page.Length, CompressionDictionaryCodingTests.Dictionary).Output);
    }

    [TestMethod]
    public async Task ServeAsync_Http3DcbOffered_CarriesTheSameBody()
    {
        using var client = new Http3TestClient
        {
            ProtocolServerPolicy = new AnonymousAuthenticationPolicy(),
            CompressionDictionaries = store => PagesRules(store),
        };
        await client.StartAsync(TestContext.CancellationToken, fileSystem: PagesFileSystem());

        client.Send(0, client.Request("GET", "/page.html", ("accept-encoding", "dcb"), ("available-dictionary", DictionaryHash)), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.IsTrue(response.RegularFields.Contains("content-encoding: dcb"));
        Assert.IsTrue(response.RegularFields.Contains($"content-length: {response.Body.Count}"));
        CollectionAssert.AreEqual(CompressionDictionaryCodingTests.Page, BrotliCompoundDictionaryDecoder.Decode(response.Body.ToArray().AsSpan(36), CompressionDictionaryCodingTests.Page.Length, CompressionDictionaryCodingTests.Dictionary).Output);
    }

    [TestMethod]
    public async Task ServeAsync_Http1HeadDczOffered_CarriesTheGetsHeadAndNoBody()
    {
        var get = await ServeHttp1Async("GET");
        var head = await ServeHttp1Async("HEAD");

        var getHeadEnd = Encoding.Latin1.GetString(get).IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
        Assert.AreEqual(head.Length, Encoding.Latin1.GetString(head).IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4);
        var headText = Encoding.Latin1.GetString(head);
        StringAssert.Contains(headText, "Content-Encoding: dcz\r\n", StringComparison.Ordinal);
        StringAssert.Contains(headText, $"Content-Length: {get.Length - getHeadEnd}\r\n", StringComparison.Ordinal);
        StringAssert.Contains(headText, "ETag: \"", StringComparison.Ordinal);
        StringAssert.Contains(headText, "-dcz\"\r\n", StringComparison.Ordinal);
        StringAssert.Contains(headText, "Vary: Accept-Encoding, Available-Dictionary\r\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_Http2HeadDczOffered_CarriesTheGetsHeadAndNoBody()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(
            Http2TestClient.Start(),
            client.Headers(1, Http2TestClient.RequestFields("HEAD", "/page.html", ("accept-encoding", "dcz"), ("available-dictionary", DictionaryHash)), true),
            client.Get(3, "/page.html", true, ("accept-encoding", "dcz"), ("available-dictionary", DictionaryHash)));
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));

        await PagesServer().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var responses = Http2TestClient.Responses(connection.WrittenBytes);
        var head = responses[1];
        var get = responses[3];
        Assert.IsEmpty(head.Body);
        Assert.AreEqual("dcz", head.Fields.Single(field => field.Name == "content-encoding").Value);
        Assert.AreEqual(get.Body.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), head.Fields.Single(field => field.Name == "content-length").Value);
        Assert.AreEqual(get.Fields.Single(field => field.Name == "etag").Value, head.Fields.Single(field => field.Name == "etag").Value);
        Assert.AreEqual("accept-encoding, available-dictionary", head.Fields.Single(field => field.Name == "vary").Value.ToLowerInvariant());
    }

    [TestMethod]
    public async Task ServeAsync_Http3HeadDcbOffered_CarriesTheGetsHeadAndNoBody()
    {
        using var client = new Http3TestClient
        {
            ProtocolServerPolicy = new AnonymousAuthenticationPolicy(),
            CompressionDictionaries = store => PagesRules(store),
        };
        await client.StartAsync(TestContext.CancellationToken, fileSystem: PagesFileSystem());

        client.Send(0, client.Request("GET", "/page.html", ("accept-encoding", "dcb"), ("available-dictionary", DictionaryHash)), fin: true);
        client.Send(4, client.Request("HEAD", "/page.html", ("accept-encoding", "dcb"), ("available-dictionary", DictionaryHash)), fin: true);
        await client.UntilAsync(() => client.HasEnded(0) && client.HasEnded(4), TestContext.CancellationToken);

        var get = client.Response(0);
        var head = client.Response(4);
        Assert.IsEmpty(head.Body);
        Assert.IsTrue(head.RegularFields.Contains("content-encoding: dcb"));
        Assert.IsTrue(head.RegularFields.Contains($"content-length: {get.Body.Count}"));
        Assert.IsTrue(head.RegularFields.Contains("vary: Accept-Encoding, Available-Dictionary"));
    }

    private async Task<byte[]> ServeHttp1Async(string method)
    {
        var request = $"{method} /page.html HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAccept-Encoding: dcz\r\nAvailable-Dictionary: {DictionaryHash}\r\n\r\n";
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii(request)));

        await PagesServer().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        return connection.WrittenBytes;
    }

    [TestMethod]
    public async Task ServeAsync_ADictionaryAnswerAndAMiss_AreRecordedWithTheirPathsCodingsReasonsAndSizes()
    {
        var store = new ContentStore(Root, PagesFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var rules = PagesRules(store);
        var server = new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { CompressionDictionaries = rules };
        var wrongHash = ":" + Convert.ToBase64String(new byte[32]) + ":";
        var requests = $"GET /page.html HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAccept-Encoding: dcz\r\nAvailable-Dictionary: {DictionaryHash}\r\nDictionary-ID: \"v1\"\r\n\r\n"
            + $"GET /page.html HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAccept-Encoding: dcz\r\nAvailable-Dictionary: {wrongHash}\r\nConnection: close\r\n\r\n"
            + "GET /page.html HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAccept-Encoding: dcz\r\nConnection: close\r\n\r\n";
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii(requests)));

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var uses = rules.Uses;
        Assert.HasCount(2, uses);
        Assert.AreEqual(("/page.html", "/dict.bin", "dcz", null, "v1"), (uses[0].Path, uses[0].DictionaryPath, uses[0].Coding, uses[0].Reason, uses[0].DictionaryId));
        Assert.AreEqual(CompressionDictionaryCodingTests.Page.Length, uses[0].OriginalBytes);
        Assert.IsGreaterThan(0, uses[0].EncodedBytes);
        Assert.AreEqual(("/page.html", null, "dcz", "hash-mismatch"), (uses[1].Path, uses[1].DictionaryPath, uses[1].Coding, uses[1].Reason));
    }

    private static string DictionaryHash => ":" + Convert.ToBase64String(SHA256.HashData(CompressionDictionaryCodingTests.Dictionary)) + ":";

    private static UnitTestInMemoryContentFileSystem PagesFileSystem() => StandardFileSystem()
        .AddFile(Path.Join(Root, "dict.bin"), CompressionDictionaryCodingTests.Dictionary, FileTime)
        .AddFile(Path.Join(Root, "page.html"), CompressionDictionaryCodingTests.Page, FileTime);

    private static HttpProtocolServer PagesServer()
    {
        var store = new ContentStore(Root, PagesFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);

        return new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { CompressionDictionaries = PagesRules(store) };
    }

    private static CompressionDictionaryRules PagesRules(ContentStore store) =>
        new(store, [CompressionDictionaryRuleTests.Rule("/dict.bin", null, null, null)]);

    private static HttpProtocolServer Server(bool withDictionary)
    {
        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);

        return new HttpProtocolServer(store, new AnonymousAuthenticationPolicy())
        {
            CompressionDictionaries = withDictionary ? Rules(store) : null,
        };
    }

    private static CompressionDictionaryRules Rules(ContentStore store) =>
        new(store, [CompressionDictionaryRuleTests.Rule("/file.txt", null, null, null)]);
}
