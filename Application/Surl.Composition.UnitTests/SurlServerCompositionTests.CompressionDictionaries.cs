using System.Security.Cryptography;
using System.Text;
using Surl.Cli;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--compression-dictionary</c> reaching the composed HTTP server and HTTP/3 server through their one shared set of dictionary
/// rules (ADR-0214 decision 2, BL-2671), over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private static readonly byte[] DictionaryBytes = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("<html><body><p>shared page text</p>", 40)));

    [TestMethod]
    public async Task ComposeAsync_HttpWithCompressionDictionary_MarksTheFileAsADictionary()
    {
        var reply = await ReplyAsync(DictionaryRequest("/dict/site.dict", null), "--compression-dictionary", "/dict/site.dict;match=/pages/*;id=v1");

        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        StringAssert.Contains(reply, "Use-As-Dictionary: match=\"/pages/*\", id=\"v1\"");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutCompressionDictionary_DoesNotMarkTheFile()
    {
        var reply = await ReplyAsync(DictionaryRequest("/dict/site.dict", null));

        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        Assert.DoesNotContain("Use-As-Dictionary", reply, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Vary:", reply, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithCompressionDictionary_AnswersAMatchingRequestWithDcz()
    {
        var hash = Convert.ToBase64String(SHA256.HashData(DictionaryBytes));

        var reply = await ReplyAsync(
            DictionaryRequest("/pages/a.html", $":{hash}:"), "--compression-dictionary", "/dict/site.dict;match=/pages/*");

        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        StringAssert.Contains(reply, "Content-Encoding: dcz");
        StringAssert.Contains(reply, "Vary: Accept-Encoding, Available-Dictionary");
    }

    [TestMethod]
    public async Task ComposeAsync_CompressionDictionaryWithABadMatch_RefusesWithFailedInit()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--compression-dictionary", "/dict/site.dict;match=/a/(b)", "--allow-anonymous", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams,
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure?.ExitCode);
        StringAssert.StartsWith(start.Failure?.Lines.Single(), "(2) option --compression-dictionary: match: ");
    }

    [TestMethod]
    public async Task ComposeAsync_CompressionDictionaryWithABadPath_RefusesWithFailedInit()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--compression-dictionary", "dict.bin", "--allow-anonymous", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams,
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure?.ExitCode);
        StringAssert.StartsWith(start.Failure?.Lines.Single(), "(2) option --compression-dictionary: path: ");
    }

    [TestMethod]
    public async Task ComposeAsync_CompressionDictionaryWithNoHttpListenUrl_StartsWithoutRules()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--compression-dictionary", "/dict/site.dict", "--allow-anonymous", "ftp://127.0.0.1:0/"),
            new StartTestSeams().Seams,
            TestContext.CancellationToken);

        Assert.IsNull(start.Failure);
        await using var serving = start.Serving!;
    }

    [TestMethod]
    public void ComposeHttp3ProtocolServer_WithDictionaryRules_GivesTheHttp3ServerThoseRules()
    {
        var services = SurlServerComposition.ComposeUnservedProtocolServices(
            SurlServerComposition.ComposeContentStore(new SurlCommandLine(), TimeProvider.System), TimeProvider.System);
        var rules = new Surl.Protocol.Http.CompressionDictionaryRules(services.GetStore<ContentStore>(), []);
        using var key = System.Security.Cryptography.ECDsa.Create();

        var server = SurlServerComposition.ComposeHttp3ProtocolServer(
            new SurlCommandLine(),
            services.GetStore<ContentStore>(),
            services.AuthenticationPolicyFor("https"),
            new QuicServerCertificate([new byte[] { 1 }], key),
            [],
            TimeProvider.System,
            null,
            null,
            null,
            null,
            compressionDictionaries: rules);

        Assert.AreSame(rules, server.CompressionDictionaries);
    }
    private static string DictionaryRequest(string path, string? availableDictionary) =>
        $"GET {path} HTTP/1.1\r\nHost: x\r\nConnection: close\r\nAccept-Encoding: dcz\r\n"
        + (availableDictionary is null ? string.Empty : $"Available-Dictionary: {availableDictionary}\r\n") + "\r\n";

    private async Task<string> ReplyAsync(string request, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]),
            seams.Seams with { TimeProvider = new SteppingTimeProvider() },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        await SeedDictionaryFileAsync(serving, "/dict/site.dict", DictionaryBytes);
        await SeedDictionaryFileAsync(serving, "/pages/a.html", [.. DictionaryBytes, .. "<p>and more</p>"u8.ToArray()]);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return Encoding.ASCII.GetString(connection.WrittenBytes);
    }

    private async Task SeedDictionaryFileAsync(ComposedServing serving, string path, byte[] bytes)
    {
        await using var contents = new MemoryStream(bytes);
        Assert.AreEqual(ContentUploadResult.Written, await serving.Stores.SeedFileAsync(path, contents, TestContext.CancellationToken));
    }
}
