using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.Core;
using Surl.Otlp;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// The store changes an HTTP request causes, a received OTLP export and a compression dictionary use or miss, name the exchange of
/// that request (BL-3003), shown through an HTTP server over an in-memory connection.
/// </summary>
[TestClass]
public sealed class HttpStoreChangeExchangeIdTests
{
    private const string Dictionary = "the dictionary";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Publish_AnExportARequestSends_CarriesItsExchangeId()
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        await using var instance = TestStoreInstance.Create(files: files);
        var telemetry = new OtlpTelemetryStore(TimeProvider.System, instance.Events);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await ServeAsync(Server(files, new OtlpReceiver(telemetry), null), 41, Post("/v1/traces") + Post("/v1/metrics") + Post("/v1/logs"));

        Assert.AreEqual(string.Join(";", "otlp written 41", "otlp written 41", "otlp written 41"), string.Join(";", Changes(subscription)));
    }

    [TestMethod]
    public async Task Publish_ACompressionDictionaryUseAndAMiss_CarryTheExchangeIdOfTheirRequest()
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        AddFile(files, "dictionary.bin", Dictionary);
        AddFile(files, "page.txt", "the page");
        Assert.IsTrue(CompressionDictionaryRule.TryCreate("/dictionary.bin", "/page*", null, null, out var rule, out _));
        var rules = new CompressionDictionaryRules(Store(files), [rule!]);
        await using var instance = TestStoreInstance.Create(files: files, additionalStoresOverEvents: [events => CompressionDictionaryStoreRegistration.For(rules, events)]);
        var server = Server(files, null, rules);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await ServeAsync(server, 42, Get(SHA256.HashData(Encoding.UTF8.GetBytes(Dictionary))));
        await ServeAsync(server, 43, Get(new byte[32]));

        Assert.AreEqual(string.Join(";", "compression_dictionaries used 42", "compression_dictionaries missed 43"), string.Join(";", Changes(subscription)));
    }

    private static HttpProtocolServer Server(InMemoryContentFileSystem files, OtlpReceiver? otlp, CompressionDictionaryRules? dictionaries) =>
        new(Store(files), new AnonymousAuthenticationPolicy()) { OtlpReceiver = otlp, CompressionDictionaries = dictionaries };

    private static ContentStore Store(InMemoryContentFileSystem files) =>
        new(InMemoryContentFileSystem.RootPath, files, ContentExposureOptions.ServeEverythingInsideTheRoot);

    private static void AddFile(InMemoryContentFileSystem files, string name, string text)
    {
        using var file = files.CreateFileForAsyncWrite(Path.Join(InMemoryContentFileSystem.RootPath, name));
        file.Write(Encoding.UTF8.GetBytes(text));
    }

    private static string Post(string path) =>
        $"POST {path} HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\nContent-Length: 2\r\n\r\n{{}}";

    private static string Get(byte[] dictionaryHash) =>
        string.Create(CultureInfo.InvariantCulture, $"GET /page.txt HTTP/1.1\r\nHost: x\r\nAccept-Encoding: dcz\r\nAvailable-Dictionary: :{Convert.ToBase64String(dictionaryHash)}:\r\n\r\n");

    private async Task ServeAsync(HttpProtocolServer server, long exchangeId, string requests)
    {
        var connection = new InMemoryConnection([Encoding.ASCII.GetBytes(requests)]);
        var context = new ExchangeContext(
            exchangeId, new ListenUrl("http", "127.0.0.1", 80), connection.LocalEndPoint, connection.RemoteEndPoint, new RecordingExchangeLog(), TimeProvider.System, TestContext.CancellationToken);
        await server.ServeAsync(connection, context);
    }

    private static string[] Changes(SurlEventSubscription subscription)
    {
        var changes = new List<string>();
        while (subscription.TryRead(out var next))
        {
            if (next is StoreChangedEvent changed)
            {
                changes.Add($"{changed.Store.Text} {changed.Change.Text} {changed.ExchangeId}");
            }
        }

        return [.. changes];
    }
}
