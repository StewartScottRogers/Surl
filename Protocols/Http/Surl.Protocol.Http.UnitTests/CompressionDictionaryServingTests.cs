using System.Text;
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
