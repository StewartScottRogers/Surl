using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build writes to and locks a folder on a live, in-process <c>surl --webdav --allow-uploads</c>
/// (ADR-0213; BL-2662). Upstream curl 8.21.0 has no WebDAV option, so each request is made with generic options
/// (<c>-X METHOD</c>, <c>-H</c>, <c>--data-binary @file</c>, <c>-T</c>, always <c>--http1.1</c> so every platform pins the same
/// exchange). One case per request: <c>MKCOL</c>, <c>PUT</c>, <c>COPY</c> and <c>MOVE</c> with <c>Destination</c>,
/// <c>PROPPATCH</c>, <c>LOCK</c>, a <c>PUT</c> to the locked file (<c>423</c>) and the same <c>PUT</c> with <c>If</c>
/// (<c>204</c>), <c>UNLOCK</c> and <c>DELETE</c>. The answers are judged by RFC 4918 (sections 9.3, 9.6, 9.7, 9.8, 9.10, 9.11,
/// 7.5, 10.4 and 8.7). Each case runs twice on a fresh instance holding the same state: curl live, checking its exit code
/// (0), the status and the head fields, and the folder on disk afterwards; and the bytes curl was recorded sending with
/// <c>Record-CurlExchange.ps1</c> on 2026-12-12 (Fixtures/README.md), replayed with the host and lock token replaced, checking
/// the same status and the same folder. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlWritesAWebDavFolderOnSurlTests
{
    private const string RecordedHost = "127.0.0.1:18140";
    private const string RecordedLockToken = "opaquelocktoken:00000000-0000-0000-0000-000000000001";

    private static readonly byte[] OriginalFile = "original\n"u8.ToArray();
    private static readonly byte[] UploadedFile = "written by PUT\n"u8.ToArray();

    private const string PropPatchBody =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><propertyupdate xmlns=\"DAV:\" xmlns:Z=\"urn:surl-test\"><set><prop><Z:colour>blue</Z:colour></prop></set></propertyupdate>";

    private const string LockBody =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><lockinfo xmlns=\"DAV:\"><lockscope><exclusive/></lockscope><locktype><write/></locktype><owner>curl</owner></lockinfo>";

    private const string AllPropBody = "<?xml version=\"1.0\" encoding=\"utf-8\"?><propfind xmlns=\"DAV:\"><allprop/></propfind>";

    private static readonly XNamespace Dav = "DAV:";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("webdav-mkcol", 201)]
    [DataRow("webdav-put", 201)]
    [DataRow("webdav-copy", 201)]
    [DataRow("webdav-move", 201)]
    [DataRow("webdav-proppatch", 207)]
    [DataRow("webdav-lock", 200)]
    [DataRow("webdav-put-locked", 423)]
    [DataRow("webdav-put-with-if", 204)]
    [DataRow("webdav-unlock", 204)]
    [DataRow("webdav-delete", 204)]
    public async Task Request_ExitsZeroWithTheStatusRfc4918SaysAndLeavesTheFolderTheSequenceShould(string fixture, int status)
    {
        await using var surl = await StartWithStateForAsync(fixture);
        var token = await LockForAsync(surl, fixture);

        var answer = await RunWithCurlAsync(surl, fixture, token);

        Assert.AreEqual(status, answer.Status, answer.Text);
        await AssertFolderAfterAsync(surl, fixture, answer, token);
    }

    [TestMethod]
    [DataRow("webdav-mkcol", 201)]
    [DataRow("webdav-put", 201)]
    [DataRow("webdav-copy", 201)]
    [DataRow("webdav-move", 201)]
    [DataRow("webdav-proppatch", 207)]
    [DataRow("webdav-lock", 200)]
    [DataRow("webdav-put-locked", 423)]
    [DataRow("webdav-put-with-if", 204)]
    [DataRow("webdav-unlock", 204)]
    [DataRow("webdav-delete", 204)]
    public async Task RecordedRequest_IsAnsweredAsTheLiveCurlRunShows(string fixture, int status)
    {
        await using var surl = await StartWithStateForAsync(fixture);
        var token = await LockForAsync(surl, fixture);

        var answer = await ReplayAsync(surl, ReadFixtureRequest(fixture, surl, token));

        Assert.AreEqual(status, answer.Status, answer.Text);
        await AssertFolderAfterAsync(surl, fixture, answer, token);
    }

    private async Task AssertFolderAfterAsync(SurlOnLoopback surl, string fixture, Answer answer, string? token)
    {
        var folder = Path.Combine(surl.ServedDirectory!, "docs");
        switch (fixture)
        {
            case "webdav-mkcol":
                Assert.IsTrue(Directory.Exists(folder));
                Assert.AreEqual("/docs/", answer.Field("Location") is { } location ? new Uri(location).AbsolutePath : "/docs/");
                break;
            case "webdav-put":
                CollectionAssert.AreEqual(UploadedFile, await File.ReadAllBytesAsync(Path.Combine(folder, "a.txt"), TestContext.CancellationToken));
                break;
            case "webdav-copy":
                CollectionAssert.AreEqual(OriginalFile, await File.ReadAllBytesAsync(Path.Combine(folder, "a.txt"), TestContext.CancellationToken));
                CollectionAssert.AreEqual(OriginalFile, await File.ReadAllBytesAsync(Path.Combine(folder, "b.txt"), TestContext.CancellationToken));
                break;
            case "webdav-move":
                Assert.IsFalse(File.Exists(Path.Combine(folder, "b.txt")));
                CollectionAssert.AreEqual(OriginalFile, await File.ReadAllBytesAsync(Path.Combine(folder, "c.txt"), TestContext.CancellationToken));
                break;
            case "webdav-proppatch":
                StringAssert.Contains(answer.Body, "HTTP/1.1 200");
                StringAssert.Contains(answer.Body, "colour");
                await AssertDeadPropertyAsync(surl);
                break;
            case "webdav-lock":
                StringAssert.StartsWith(answer.Field("Lock-Token"), "<urn:uuid:");
                StringAssert.Contains(answer.Body, "lockdiscovery");
                Assert.AreEqual(423, (await PutWithCurlAsync(surl, null)).Status, "the file stays locked");
                break;
            case "webdav-put-locked":
                StringAssert.Contains(answer.Body, "lock-token-submitted");
                CollectionAssert.AreEqual(OriginalFile, await File.ReadAllBytesAsync(Path.Combine(folder, "a.txt"), TestContext.CancellationToken));
                break;
            case "webdav-put-with-if":
                CollectionAssert.AreEqual(UploadedFile, await File.ReadAllBytesAsync(Path.Combine(folder, "a.txt"), TestContext.CancellationToken));
                break;
            case "webdav-unlock":
                Assert.AreEqual(204, (await PutWithCurlAsync(surl, null)).Status, "the file is no longer locked");
                CollectionAssert.AreEqual(UploadedFile, await File.ReadAllBytesAsync(Path.Combine(folder, "a.txt"), TestContext.CancellationToken));
                break;
            case "webdav-delete":
                Assert.IsFalse(File.Exists(Path.Combine(folder, "a.txt")));
                Assert.IsTrue(Directory.Exists(folder));
                break;
            default:
                throw new InvalidOperationException(fixture);
        }
    }

    private async Task AssertDeadPropertyAsync(SurlOnLoopback surl)
    {
        var bodyFile = await WriteFileAsync(surl, "allprop.xml", Encoding.UTF8.GetBytes(AllPropBody));
        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "-i", "--http1.1", "-X", "PROPFIND", "-H", "Depth: 0", "-H", "Content-Type: application/xml",
            "--data-binary", $"@{bodyFile}", surl.UrlOf("docs/a.txt"));
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var answer = Answer.From(result.StandardOutput);
        Assert.AreEqual(207, answer.Status, answer.Text);
        var colour = XDocument.Parse(answer.Body).Descendants(XName.Get("colour", "urn:surl-test")).Single();
        Assert.AreEqual("blue", colour.Value);
    }

    private async Task<Answer> RunWithCurlAsync(SurlOnLoopback surl, string fixture, string? token)
    {
        var folder = $"{surl.BaseUrl.GetLeftPart(UriPartial.Authority)}/docs";
        var arguments = fixture switch
        {
            "webdav-mkcol" => ["-X", "MKCOL", $"{folder}/"],
            "webdav-put" => ["-T", await WriteFileAsync(surl, "body.txt", UploadedFile), $"{folder}/a.txt"],
            "webdav-copy" => ["-X", "COPY", "-H", $"Destination: {folder}/b.txt", "-H", "Overwrite: F", $"{folder}/a.txt"],
            "webdav-move" => ["-X", "MOVE", "-H", $"Destination: {folder}/c.txt", $"{folder}/b.txt"],
            "webdav-proppatch" =>
                [
                    "-X", "PROPPATCH", "-H", "Content-Type: application/xml",
                    "--data-binary", $"@{await WriteFileAsync(surl, "proppatch.xml", Encoding.UTF8.GetBytes(PropPatchBody))}", $"{folder}/a.txt",
                ],
            "webdav-lock" => LockArguments(await WriteFileAsync(surl, "lock.xml", Encoding.UTF8.GetBytes(LockBody)), $"{folder}/a.txt"),
            "webdav-put-locked" => ["-T", await WriteFileAsync(surl, "body.txt", UploadedFile), $"{folder}/a.txt"],
            "webdav-put-with-if" =>
                ["-H", $"If: (<{token}>)", "-T", await WriteFileAsync(surl, "body.txt", UploadedFile), $"{folder}/a.txt"],
            "webdav-unlock" => ["-X", "UNLOCK", "-H", $"Lock-Token: <{token}>", $"{folder}/a.txt"],
            "webdav-delete" => ["-X", "DELETE", $"{folder}/a.txt"],
            _ => throw new InvalidOperationException(fixture),
        };

        return await CurlAsync(arguments);
    }

    private static string[] LockArguments(string bodyFile, string url) =>
        [
            "-X", "LOCK", "-H", "Depth: 0", "-H", "Timeout: Second-600", "-H", "Content-Type: application/xml",
            "--data-binary", $"@{bodyFile}", url,
        ];

    private async Task<Answer> CurlAsync(string[] arguments)
    {
        var result = await PinnedUpstreamCurl.RunAsync(TestContext, ["-sS", "-i", "--http1.1", .. arguments]);
        Assert.AreEqual(0, result.ExitCode, result.StandardError);

        return Answer.From(result.StandardOutput);
    }

    private async Task<Answer> PutWithCurlAsync(SurlOnLoopback surl, string? token)
    {
        var url = surl.UrlOf("docs/a.txt");
        var file = await WriteFileAsync(surl, "body.txt", UploadedFile);

        return await CurlAsync(token is null ? ["-T", file, url] : ["-H", $"If: (<{token}>)", "-T", file, url]);
    }

    private async Task<string?> LockForAsync(SurlOnLoopback surl, string fixture)
    {
        if (fixture is not ("webdav-put-locked" or "webdav-put-with-if" or "webdav-unlock"))
        {
            return null;
        }

        var lockFile = await WriteFileAsync(surl, "lock.xml", Encoding.UTF8.GetBytes(LockBody));
        var answer = await CurlAsync(LockArguments(lockFile, surl.UrlOf("docs/a.txt")));
        Assert.AreEqual(200, answer.Status, answer.Text);

        return answer.Field("Lock-Token")!.Trim('<', '>');
    }

    private async Task<SurlOnLoopback> StartWithStateForAsync(string fixture)
    {
        var files = fixture switch
        {
            "webdav-mkcol" or "webdav-put" => new Dictionary<string, byte[]>(),
            "webdav-move" => new Dictionary<string, byte[]> { ["docs/b.txt"] = OriginalFile },
            _ => new Dictionary<string, byte[]> { ["docs/a.txt"] = OriginalFile },
        };

        return await SurlOnLoopback.StartAsync(
            "http",
            files,
            fixture == "webdav-mkcol" ? [] : ["docs"],
            ["--allow-anonymous", "--allow-uploads", "--webdav"],
            TestContext.CancellationToken);
    }

    private async Task<string> WriteFileAsync(SurlOnLoopback surl, string name, byte[] contents)
    {
        var path = Path.Combine(Path.GetTempPath(), $"surl-webdav-{surl.BaseUrl.Port}-{name}");
        await File.WriteAllBytesAsync(path, contents, TestContext.CancellationToken);

        return path;
    }

    private static byte[] ReadFixtureRequest(string fixture, SurlOnLoopback surl, string? token)
    {
        using var stream = typeof(UpstreamCurlWritesAWebDavFolderOnSurlTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var recorded = reader.ReadToEnd().Replace(RecordedHost, $"127.0.0.1:{surl.BaseUrl.Port}");

        return Encoding.Latin1.GetBytes(token is null ? recorded : recorded.Replace(RecordedLockToken, token));
    }

    private async Task<Answer> ReplayAsync(SurlOnLoopback surl, byte[] request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", surl.BaseUrl.Port, TestContext.CancellationToken);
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

    private sealed record Answer(string[] Head, string Body)
    {
        public string Text => string.Join("\r\n", Head) + "\r\n\r\n" + Body;

        public int Status => int.Parse(Head[0].Split(' ')[1]);

        public static Answer From(byte[] output)
        {
            var text = Encoding.UTF8.GetString(output);
            var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, separator, text);

            return new Answer(text[..separator].Split("\r\n"), text[(separator + 4)..]);
        }

        public string? Field(string name) =>
            Head.FirstOrDefault(line => line.StartsWith($"{name}: ", StringComparison.OrdinalIgnoreCase))?[(name.Length + 2)..];
    }
}
