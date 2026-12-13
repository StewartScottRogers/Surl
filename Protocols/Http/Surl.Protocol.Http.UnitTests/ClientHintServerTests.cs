using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>An HTTP server given client-hint rules answers a real request with them; one given none answers as before (ADR-0226).</summary>
[TestClass]
public sealed class ClientHintServerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_Rules_AdvertiseVaryAndChooseTheFile()
    {
        var rules = new ClientHintVariantRules([new("/file.txt", "Sec-CH-UA-Mobile", "?1", "/mobile.html")]);
        var headers = new ClientHintHeaderRules([new("*", ["Sec-CH-UA-Mobile"])], [new("*", ["Sec-CH-UA-Mobile"])]);

        var (written, events) = await ServeAsync(headers, rules, "Sec-CH-UA-Mobile: ?1\r\n");

        StringAssert.Contains(written, "Accept-CH: Sec-CH-UA-Mobile\r\nCritical-CH: Sec-CH-UA-Mobile\r\nVary: Sec-CH-UA-Mobile\r\n");
        StringAssert.EndsWith(written, "Mobile.\n");
        Assert.AreEqual(1, Assert.ContainsSingle(events.Events.OfType<ClientHintRuleAppliedEvent>()).RuleNumber);
    }

    [TestMethod]
    public async Task ServeAsync_NoRules_IsByteForByteAsBefore()
    {
        var (plain, _) = await ServeAsync(null, null, string.Empty);

        Assert.DoesNotContain("Accept-CH", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("Vary", plain, StringComparison.Ordinal);
        StringAssert.EndsWith(plain, HttpServerHarness.FileBody);
    }

    private async Task<(string Written, RecordingSurlEventPublisher Events)> ServeAsync(ClientHintHeaderRules? headers, ClientHintVariantRules? variants, string extraFields)
    {
        var fileSystem = HttpServerHarness.StandardFileSystem().AddFile(Path.Join(HttpServerHarness.Root, "mobile.html"), Encoding.ASCII.GetBytes("Mobile.\n"), HttpServerHarness.FileTime);
        var store = new ContentStore(HttpServerHarness.Root, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot);
        var server = new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { ClientHintHeaders = headers, ClientHintVariants = variants };
        var events = new RecordingSurlEventPublisher();
        var request = Encoding.ASCII.GetBytes("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nUser-Agent: curl/8.21.0\r\nAccept: */*\r\n" + extraFields + "\r\n");
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));

        await server.ServeAsync(connection, HttpServerHarness.Context(new RecordingExchangeLog(), new ManualTimeProvider(HttpServerHarness.Now), TestContext.CancellationToken) with { Events = events });

        return (Encoding.Latin1.GetString(connection.WrittenBytes), events);
    }
}
