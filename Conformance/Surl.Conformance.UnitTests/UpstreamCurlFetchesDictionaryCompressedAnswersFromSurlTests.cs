using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Surl.Api;
using Surl.Compression;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build fetches a compression dictionary and a page compressed with it from a live in-process
/// <c>surl --compression-dictionary</c> (ADR-0214; BL-2674). Upstream curl 8.21.0 has no dictionary option and does not decode
/// <c>dcb</c> or <c>dcz</c>, so it does what it can: <c>GET</c> the dictionary and read <c>Use-As-Dictionary</c> with <c>-D</c>
/// (RFC 9842 section 2.1), then send <c>-H "Available-Dictionary: :&lt;base64 SHA-256&gt;:"</c> (section 2.2) with
/// <c>-H "Accept-Encoding: dcb"</c> or <c>dcz</c> and write the encoded body as it came with <c>-o</c>. The test checks that body
/// by RFC 9842: section 4 for <c>dcb</c> (the bytes <c>FF 44 43 42</c> and the 32-byte SHA-256, then a Shared Brotli stream) and
/// section 5 for <c>dcz</c> (the 8 bytes <c>5E 2A 4D 18 20 00 00 00</c> and the SHA-256, a Zstandard skippable frame, then a
/// Zstandard frame with the dictionary as a raw prefix), decoding it with Surl's own <c>Surl.Compression</c>. Section 6.2 asks for
/// <c>Vary</c>. Each request curl sends is checked against the bytes recorded with <c>Record-CurlExchange.ps1</c> on 2026-12-12
/// (Fixtures/README.md), with the host and the hash replaced, and the same recorded bytes are replayed over a socket.
/// Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlFetchesDictionaryCompressedAnswersFromSurlTests
{
    private static readonly byte[] Dictionary = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(0, 60)
        .Select(index => $"line {index}: the quick brown fox jumps over the lazy dog while the dictionary holds shared text\n")));

    private static readonly byte[] Page = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(0, 60)
        .Select(index => $"line {index}: the quick brown fox jumps over the lazy dog while the page repeats shared text\n")));

    private static readonly byte[] DcbHeader = [0xFF, 0x44, 0x43, 0x42];

    private static readonly byte[] DczHeader = [0x5E, 0x2A, 0x4D, 0x18, 0x20, 0x00, 0x00, 0x00];

    private readonly List<IDisposable> disposables = [];

    public TestContext TestContext { get; set; } = null!;

    private static byte[] DictionaryHash => SHA256.HashData(Dictionary);

    private static string AvailableDictionary => ":" + Convert.ToBase64String(DictionaryHash) + ":";

    [TestCleanup]
    public void DisposeFiles()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    [TestMethod]
    public async Task DictionaryGet_ExitsZeroAndShowsUseAsDictionaryWithTheFileUnchanged()
    {
        await using var server = await StartAsync();
        var folder = NewFolder();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--http1.1", "-D", Path.Combine(folder, "head.txt"), "-o", Path.Combine(folder, "body.bin"), Url(server, "site.dict"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var head = await ReadHeadAsync(folder);
        Assert.AreEqual("HTTP/1.1 200 OK", head[0]);
        Assert.AreEqual("match=\"/pages/*\", id=\"v1\"", Field(head, "Use-As-Dictionary"));
        CollectionAssert.AreEqual(Dictionary, await File.ReadAllBytesAsync(Path.Combine(folder, "body.bin"), TestContext.CancellationToken));
        AssertCurlSentTheRecordedRequest(server, "dictionary-get");
    }

    [TestMethod]
    public async Task DcbGet_ExitsZeroAndWritesAHeaderedBodyThatDecodesToThePage()
    {
        await using var server = await StartAsync();
        var folder = NewFolder();

        var result = await FetchPageAsync(server, folder, "dcb");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var head = await ReadHeadAsync(folder);
        var body = await File.ReadAllBytesAsync(Path.Combine(folder, "body.bin"), TestContext.CancellationToken);
        AssertIsAnEncodedAnswer(head, body, "dcb");
        CollectionAssert.AreEqual(DcbHeader, body[..4]);
        CollectionAssert.AreEqual(DictionaryHash, body[4..36]);
        CollectionAssert.AreEqual(Page, BrotliCompoundDictionaryDecoder.Decode(body.AsSpan(36), Page.Length, Dictionary).Output);
        AssertCurlSentTheRecordedRequest(server, "dictionary-dcb-get");
    }

    [TestMethod]
    public async Task DczGet_ExitsZeroAndWritesAHeaderedBodyThatDecodesToThePageAndIsSmallerThanIt()
    {
        await using var server = await StartAsync();
        var folder = NewFolder();

        var result = await FetchPageAsync(server, folder, "dcz");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var head = await ReadHeadAsync(folder);
        var body = await File.ReadAllBytesAsync(Path.Combine(folder, "body.bin"), TestContext.CancellationToken);
        AssertIsAnEncodedAnswer(head, body, "dcz");
        CollectionAssert.AreEqual(DczHeader, body[..8]);
        CollectionAssert.AreEqual(DictionaryHash, body[8..40]);
        CollectionAssert.AreEqual(Page, ZstdFrameDecoder.Decode(body.AsSpan(40), Page.Length, Dictionary).Output);
        Assert.IsLessThan(Page.Length, body.Length);
        AssertCurlSentTheRecordedRequest(server, "dictionary-dcz-get");
    }

    [TestMethod]
    public async Task PageGetWithAnotherHash_ExitsZeroAndWritesThePageUnencoded()
    {
        await using var server = await StartAsync();
        var folder = NewFolder();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--http1.1", "-D", Path.Combine(folder, "head.txt"), "-o", Path.Combine(folder, "body.bin"),
            "-H", "Available-Dictionary: :" + Convert.ToBase64String(new byte[32]) + ":", "-H", "Accept-Encoding: dcb, dcz", Url(server, "pages/a.html"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var head = await ReadHeadAsync(folder);
        Assert.IsNull(Field(head, "Content-Encoding"));
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(head, "Vary"));
        CollectionAssert.AreEqual(Page, await File.ReadAllBytesAsync(Path.Combine(folder, "body.bin"), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task RecordedDictionaryGet_IsAnsweredWithTheMarkedDictionary()
    {
        await using var server = await StartAsync();

        var answer = await ReplayAsync(server, ReadFixtureRequest("dictionary-get", server));

        Assert.AreEqual(200, answer.Status, answer.Text);
        StringAssert.Contains(answer.Text, "Use-As-Dictionary: match=\"/pages/*\", id=\"v1\"");
        CollectionAssert.AreEqual(Dictionary, answer.Body);
    }

    [TestMethod]
    [DataRow("dictionary-dcb-get", "dcb")]
    [DataRow("dictionary-dcz-get", "dcz")]
    public async Task RecordedPageGet_IsAnsweredWithTheEncodedPage(string fixture, string coding)
    {
        await using var server = await StartAsync();

        var answer = await ReplayAsync(server, ReadFixtureRequest(fixture, server));

        Assert.AreEqual(200, answer.Status, answer.Text);
        StringAssert.Contains(answer.Text, "Content-Encoding: " + coding);
        StringAssert.Contains(answer.Text, "Vary: Accept-Encoding, Available-Dictionary");
        var decoded = coding == "dcz"
            ? ZstdFrameDecoder.Decode(answer.Body.AsSpan(40), Page.Length, Dictionary).Output
            : BrotliCompoundDictionaryDecoder.Decode(answer.Body.AsSpan(36), Page.Length, Dictionary).Output;
        CollectionAssert.AreEqual(Page, decoded);
    }

    // RFC 9842 section 6.2: a response compressed with a dictionary MUST carry Vary; the example is "accept-encoding, available-dictionary".
    private static void AssertIsAnEncodedAnswer(string[] head, byte[] body, string coding)
    {
        Assert.AreEqual("HTTP/1.1 200 OK", head[0]);
        Assert.AreEqual(coding, Field(head, "Content-Encoding"));
        Assert.AreEqual("Accept-Encoding, Available-Dictionary", Field(head, "Vary"));
        Assert.AreEqual(body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(head, "Content-Length"));
    }

    private static string? Field(string[] head, string name)
    {
        var prefix = name + ":";
        var line = head.FirstOrDefault(candidate => candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

        return line?[prefix.Length..].Trim();
    }

    private static string Url(SurlServer server, string path) => $"http://127.0.0.1:{server.BoundUrl.Port}/{path}";

    // What curl sent must be the recorded request, with the recorder's host replaced and, for a page, the hash replaced by the dictionary's.
    private static void AssertCurlSentTheRecordedRequest(SurlServer server, string fixture)
    {
        var expected = Encoding.Latin1.GetString(ReadFixtureRequest(fixture, server));
        var received = server.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received)).ToList();
        CollectionAssert.Contains(received, expected, $"curl's request for {fixture} differs from the recorded one.");
    }

    private static byte[] ReadFixtureRequest(string fixture, SurlServer server)
    {
        using var stream = typeof(UpstreamCurlFetchesDictionaryCompressedAnswersFromSurlTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var request = Regex.Replace(reader.ReadToEnd(), @"Host: 127\.0\.0\.1:\d+", $"Host: 127.0.0.1:{server.BoundUrl.Port}");
        request = Regex.Replace(request, @"Available-Dictionary: :[^:\r\n]*:", "Available-Dictionary: " + AvailableDictionary);

        return Encoding.Latin1.GetBytes(request);
    }

    private Task<UpstreamCurlRunResult> FetchPageAsync(SurlServer server, string folder, string coding) =>
        PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--http1.1", "-D", Path.Combine(folder, "head.txt"), "-o", Path.Combine(folder, "body.bin"),
            "-H", "Available-Dictionary: " + AvailableDictionary, "-H", "Accept-Encoding: " + coding, Url(server, "pages/a.html"));

    private async Task<string[]> ReadHeadAsync(string folder) =>
        (await File.ReadAllTextAsync(Path.Combine(folder, "head.txt"), TestContext.CancellationToken))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private async Task<Answer> ReplayAsync(SurlServer server, byte[] request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", server.BoundUrl.Port, TestContext.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(request, TestContext.CancellationToken);
        await stream.FlushAsync(TestContext.CancellationToken);
        var received = new List<byte>();
        var buffer = new byte[4096];
        var expectedLength = int.MaxValue;
        while (received.Count < expectedLength)
        {
            var count = await stream.ReadAsync(buffer, TestContext.CancellationToken);
            if (count == 0)
            {
                break;
            }

            received.AddRange(buffer.AsSpan(0, count));
            expectedLength = ExpectedAnswerLength(Encoding.Latin1.GetString([.. received]));
        }

        return Answer.From([.. received]);
    }

    private static int ExpectedAnswerLength(string answerSoFar)
    {
        var separator = answerSoFar.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (separator < 0)
        {
            return int.MaxValue;
        }

        var lengthField = answerSoFar[..separator].Split("\r\n")
            .FirstOrDefault(line => line.StartsWith("Content-Length: ", StringComparison.OrdinalIgnoreCase));

        return lengthField is null ? separator + 4 : separator + 4 + int.Parse(lengthField["Content-Length: ".Length..]);
    }

    private string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "surl-dictionary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        disposables.Add(new FolderRemover(folder));

        return folder;
    }

    // One instance holding the dictionary /site.dict, which marks the pages under /pages/, and the page /pages/a.html.
    private async Task<SurlServer> StartAsync()
    {
        var options = new SurlServerOptions { RecordExchanges = true, AllowAnonymous = true };
        options.Files["site.dict"] = Dictionary;
        options.Files["pages/a.html"] = Page;
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.AdditionalArguments.Add("--compression-dictionary");
        options.AdditionalArguments.Add("/site.dict;match=/pages/*;id=v1");

        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private sealed record Answer(string[] Head, byte[] Body)
    {
        public string Text => string.Join("\r\n", Head);

        public int Status => int.Parse(Head[0].Split(' ')[1]);

        public static Answer From(byte[] output)
        {
            var text = Encoding.Latin1.GetString(output);
            var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, separator, text);

            return new Answer(text[..separator].Split("\r\n"), output[(separator + 4)..]);
        }
    }

    private sealed class FolderRemover(string folder) : IDisposable
    {
        public void Dispose() => Directory.Delete(folder, recursive: true);
    }
}
