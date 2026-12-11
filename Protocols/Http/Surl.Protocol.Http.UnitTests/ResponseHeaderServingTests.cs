using System.Text;
using Surl.Content;
using Surl.Cookies;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// The response header fields (ADR-0209) as <see cref="HttpProtocolServer"/> and <see cref="Http3ProtocolServer"/> write them
/// over HTTP/1.1, HTTP/2 and HTTP/3: after the answer's own fields and its cookies, lower-cased where the version requires it.
/// </summary>
[TestClass]
public sealed class ResponseHeaderServingTests
{
    private static readonly ResponseHeaderDefinition[] Fields =
    [
        new("*", "Cache-Status", "surl; hit"),
        new("/file.txt", "Content-Digest", "sha-256=:AAAA:"),
        new("/nowhere", "X-Never", "1"),
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_Http1_WritesTheMatchingFieldsAfterTheCookies()
    {
        var server = Server(Fields, [new CookieDefinition("sid", "abc", Path: "/")]);
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n")));

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.Contains(written, "Set-Cookie: sid=abc; Path=/\r\nCache-Status: surl; hit\r\nContent-Digest: sha-256=:AAAA:\r\n\r\n");
        Assert.DoesNotContain("X-Never", written, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_Http1WithNoFieldsConfigured_AnswersAsBefore()
    {
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n");
        var plain = new InMemoryConnection(RecordedFixture.Whole(request));
        var empty = new InMemoryConnection(RecordedFixture.Whole(request));

        await Server(null, []).ServeAsync(plain, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));
        await Server([], []).ServeAsync(empty, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        CollectionAssert.AreEqual(plain.WrittenBytes, empty.WrittenBytes);
        Assert.DoesNotContain("Cache-Status", Encoding.Latin1.GetString(plain.WrittenBytes), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_Http2_WritesTheMatchingFieldsLowerCased()
    {
        var server = Server(Fields, []);
        var connection = new InMemoryConnection(RecordedFixture.Whole(RecordedFixture.ReadRequestBytes("h2-prior-knowledge-get-file")));

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        CollectionAssert.AreEqual(
            new[] { "cache-status: surl; hit", "content-digest: sha-256=:AAAA:" },
            response.Fields.TakeLast(2).Select(field => field.Name + ": " + field.Value).ToArray());
        Assert.IsFalse(response.Fields.Any(field => field.Name == "x-never"));
    }

    [TestMethod]
    public async Task ServeAsync_Http3_WritesTheMatchingFieldsLowerCased()
    {
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), ResponseHeaders = Fields };
        await client.StartAsync(TestContext.CancellationToken);

        client.Send(0, client.Request("GET", "/file.txt"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        CollectionAssert.AreEqual(
            new[] { "cache-status: surl; hit", "content-digest: sha-256=:AAAA:" },
            response.RegularFields.TakeLast(2).ToArray());
    }

    private static HttpProtocolServer Server(IReadOnlyList<ResponseHeaderDefinition>? responseHeaders, IReadOnlyList<CookieDefinition> cookies) =>
        new(new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy(), false, cookies)
        {
            ResponseHeaders = responseHeaders,
        };
}
