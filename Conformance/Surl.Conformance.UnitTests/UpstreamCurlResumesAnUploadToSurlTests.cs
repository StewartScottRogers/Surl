using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build uploads a file in pieces to a live, in-process <c>surl --allow-uploads --resumable-uploads</c>
/// (ADR-0221; BL-2729). Upstream curl 8.21.0 has no resumable-upload option, so it sends every request by hand: for tus 1.0.0
/// (https://tus.io/protocols/resumable-upload) <c>-X OPTIONS</c>, <c>-X POST -H "Tus-Resumable: 1.0.0" -H "Upload-Length: 10"</c>,
/// <c>-I</c> and <c>-X PATCH -H "Content-Type: application/offset+octet-stream" -H "Upload-Offset: k" --data-binary @part</c>;
/// for the IETF draft <c>draft-ietf-httpbis-resumable-upload-05</c> (interop version 6) <c>-X PUT -H "Upload-Complete: ?0"
/// -H "Upload-Length: 10"</c> with the first bytes, <c>-I</c>, and <c>-X PATCH -H "Content-Type: application/partial-upload"
/// -H "Upload-Offset: 4" -H "Upload-Complete: ?1"</c>. Three cases: a whole tus upload, a draft upload in two requests, and a tus
/// upload whose first <c>PATCH</c> a <c>drop;after-received-bytes=4;command=PATCH</c> fault cuts, resumed from the offset a
/// <c>HEAD</c> reports. Every request curl sends is checked against the bytes recorded with <c>Record-CurlExchange.ps1</c> on
/// 2026-12-12 (Fixtures/README.md), with the recorder's port and upload URL replaced, and the same recorded bytes are replayed
/// over a socket. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlResumesAnUploadToSurlTests
{
    private const string RecordedUploadPath = "/.surl-uploads/0123456789abcdef0123456789abcdef";

    private static readonly byte[] WholeFile = "0123456789"u8.ToArray();

    private readonly List<IDisposable> disposables = [];

    public TestContext TestContext { get; set; } = null!;

    private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    [TestCleanup]
    public void DisposeFiles()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    [TestMethod]
    public async Task TusUpload_OptionsPostHeadPatch_ExitsZeroWithTheTusAnswersAndTheWholeFileIsStored()
    {
        await using var server = await StartAsync();

        var options = await SendWithCurlAsync(server, "-X", "OPTIONS", Url(server, "/tus.bin"));
        var created = await SendWithCurlAsync(
            server, "-X", "POST", "-H", "Tus-Resumable: 1.0.0", "-H", "Upload-Length: 10", Url(server, "/tus.bin"));
        var location = created.Header("Location");
        var head = await SendWithCurlAsync(server, "-I", "-H", "Tus-Resumable: 1.0.0", Url(server, location));
        var patch = await PatchTusAsync(server, location, 0, WholeFile);
        var stored = await server.Files.ReadAsync("/tus.bin", TestContext.CancellationToken);

        AssertSucceeded(options, "204");
        Assert.AreEqual("1.0.0", options.Header("Tus-Resumable"));
        Assert.AreEqual("1.0.0", options.Header("Tus-Version"));
        StringAssert.Contains(options.Header("Tus-Extension"), "creation");
        AssertSucceeded(created, "201");
        StringAssert.StartsWith(location, "/.surl-uploads/");
        AssertSucceeded(head, "200");
        Assert.AreEqual("0", head.Header("Upload-Offset"));
        Assert.AreEqual("10", head.Header("Upload-Length"));
        AssertSucceeded(patch, "204");
        Assert.AreEqual("10", patch.Header("Upload-Offset"));
        CollectionAssert.AreEqual(WholeFile, stored.Bytes.ToArray());
        AssertCurlSentTheRecordedRequest(server, "upload-tus-options", location);
        AssertCurlSentTheRecordedRequest(server, "upload-tus-create-post", location);
        AssertCurlSentTheRecordedRequest(server, "upload-tus-head", location);
        AssertCurlSentTheRecordedRequest(server, "upload-tus-patch-whole", location);
    }

    [TestMethod]
    public async Task DraftUpload_PutOfTheFirstBytesHeadAndACompletingPatch_ExitsZeroWithTheDraftAnswersAndTheWholeFileIsStored()
    {
        await using var server = await StartAsync();
        var first = await WriteBodyAsync("0123"u8.ToArray());
        var rest = await WriteBodyAsync("456789"u8.ToArray());

        var created = await SendWithCurlAsync(
            server, "-X", "PUT", "-H", "Upload-Draft-Interop-Version: 6", "-H", "Upload-Complete: ?0", "-H", "Upload-Length: 10",
            "--data-binary", "@" + first, Url(server, "/draft.bin"));
        var location = created.Header("Location");
        var head = await SendWithCurlAsync(server, "-I", "-H", "Upload-Draft-Interop-Version: 6", Url(server, location));
        var patch = await SendWithCurlAsync(
            server, "-X", "PATCH", "-H", "Upload-Draft-Interop-Version: 6", "-H", "Content-Type: application/partial-upload",
            "-H", "Upload-Offset: 4", "-H", "Upload-Complete: ?1", "--data-binary", "@" + rest, Url(server, location));
        var stored = await server.Files.ReadAsync("/draft.bin", TestContext.CancellationToken);

        AssertSucceeded(created, "201");
        StringAssert.StartsWith(location, "/.surl-uploads/");
        Assert.AreEqual("4", created.Header("Upload-Offset"));
        Assert.AreEqual("?0", created.Header("Upload-Complete"));
        AssertSucceeded(head, "204");
        Assert.AreEqual("4", head.Header("Upload-Offset"));
        Assert.AreEqual("?0", head.Header("Upload-Complete"));
        AssertSucceeded(patch, "201");
        Assert.AreEqual("10", patch.Header("Upload-Offset"));
        Assert.AreEqual("?1", patch.Header("Upload-Complete"));
        CollectionAssert.AreEqual(WholeFile, stored.Bytes.ToArray());
        AssertCurlSentTheRecordedRequest(server, "upload-draft-create-put", location);
        AssertCurlSentTheRecordedRequest(server, "upload-draft-head", location);
        AssertCurlSentTheRecordedRequest(server, "upload-draft-patch-complete", location);
    }

    [TestMethod]
    public async Task TusUpload_FirstPatchCutAfterFourBytes_CurlExitsFiftySixHeadReportsFourAndTheResumedPatchStoresTheWholeFile()
    {
        var options = ServerOptions();
        options.Faults.Add(SurlFault.DropConnection() with { AfterReceivedBytes = 4, Command = "PATCH", Times = 1 });
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);
        var created = await SendWithCurlAsync(
            server, "-X", "POST", "-H", "Tus-Resumable: 1.0.0", "-H", "Upload-Length: 10", Url(server, "/tus.bin"));
        var location = created.Header("Location");

        var cut = await PatchTusAsync(server, location, 0, WholeFile);
        var head = await SendWithCurlAsync(server, "-I", "-H", "Tus-Resumable: 1.0.0", Url(server, location));
        var resumed = await PatchTusAsync(server, location, int.Parse(head.Header("Upload-Offset")), WholeFile[4..]);
        var stored = await server.Files.ReadAsync("/tus.bin", TestContext.CancellationToken);

        Assert.AreEqual(56, cut.ExitCode, cut.StandardError);
        Assert.AreEqual("", cut.Status);
        AssertSucceeded(head, "200");
        Assert.AreEqual("4", head.Header("Upload-Offset"));
        Assert.AreEqual("10", head.Header("Upload-Length"));
        AssertSucceeded(resumed, "204");
        Assert.AreEqual("10", resumed.Header("Upload-Offset"));
        CollectionAssert.AreEqual(WholeFile, stored.Bytes.ToArray());
        AssertCurlSentTheRecordedRequest(server, "upload-tus-patch-whole", location);
        AssertCurlSentTheRecordedRequest(server, "upload-tus-patch-resume", location);
    }

    [TestMethod]
    public async Task RecordedTusRequests_ReplayedOverASocket_AreAnsweredAsTusSpecifiesAndTheWholeFileIsStored()
    {
        await using var server = await StartAsync();

        var options = await ReplayAsync(server, "upload-tus-options", RecordedUploadPath);
        var created = await ReplayAsync(server, "upload-tus-create-post", RecordedUploadPath);
        var location = created.Header("Location");
        var head = await ReplayAsync(server, "upload-tus-head", location);
        var patch = await ReplayAsync(server, "upload-tus-patch-whole", location);
        var stored = await server.Files.ReadAsync("/tus.bin", TestContext.CancellationToken);

        Assert.AreEqual(204, options.Status, options.Text);
        Assert.AreEqual(201, created.Status, created.Text);
        Assert.AreEqual(200, head.Status, head.Text);
        Assert.AreEqual("0", head.Header("Upload-Offset"));
        Assert.AreEqual(204, patch.Status, patch.Text);
        Assert.AreEqual("10", patch.Header("Upload-Offset"));
        CollectionAssert.AreEqual(WholeFile, stored.Bytes.ToArray());
    }

    [TestMethod]
    public async Task RecordedDraftRequests_ReplayedOverASocket_AreAnsweredAsTheDraftSpecifiesAndTheWholeFileIsStored()
    {
        await using var server = await StartAsync();

        var created = await ReplayAsync(server, "upload-draft-create-put", RecordedUploadPath);
        var location = created.Header("Location");
        var head = await ReplayAsync(server, "upload-draft-head", location);
        var patch = await ReplayAsync(server, "upload-draft-patch-complete", location);
        var stored = await server.Files.ReadAsync("/draft.bin", TestContext.CancellationToken);

        Assert.AreEqual(201, created.Status, created.Text);
        Assert.AreEqual("4", created.Header("Upload-Offset"));
        Assert.AreEqual(204, head.Status, head.Text);
        Assert.AreEqual("4", head.Header("Upload-Offset"));
        Assert.AreEqual(201, patch.Status, patch.Text);
        Assert.AreEqual("?1", patch.Header("Upload-Complete"));
        CollectionAssert.AreEqual(WholeFile, stored.Bytes.ToArray());
    }

    [TestMethod]
    public async Task RecordedTusPatch_ReplayedOverASocketAndCutAfterFourBytes_ResumesFromTheHeadOffsetAndStoresTheWholeFile()
    {
        var options = ServerOptions();
        options.Faults.Add(SurlFault.DropConnection() with { AfterReceivedBytes = 4, Command = "PATCH", Times = 1 });
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);
        var created = await ReplayAsync(server, "upload-tus-create-post", RecordedUploadPath);
        var location = created.Header("Location");

        var cut = await ReplayAsync(server, "upload-tus-patch-whole", location);
        var head = await ReplayAsync(server, "upload-tus-head", location);
        var resumed = await ReplayAsync(server, "upload-tus-patch-resume", location);
        var stored = await server.Files.ReadAsync("/tus.bin", TestContext.CancellationToken);

        Assert.AreEqual("", cut.Text);
        Assert.AreEqual("4", head.Header("Upload-Offset"));
        Assert.AreEqual(204, resumed.Status, resumed.Text);
        Assert.AreEqual("10", resumed.Header("Upload-Offset"));
        CollectionAssert.AreEqual(WholeFile, stored.Bytes.ToArray());
    }

    private static void AssertSucceeded(CurlResult result, string status)
    {
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual(status, result.Status);
    }

    // What curl sent must be the recorded request whole, with only the recorder's port and upload URL replaced.
    private static void AssertCurlSentTheRecordedRequest(SurlServer server, string fixture, string location)
    {
        var expected = Encoding.Latin1.GetString(ReadFixtureRequest(fixture, server, location));
        var received = server.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received)).ToList();
        CollectionAssert.Contains(received, expected, $"curl's request for {fixture} differs from the recorded one.");
    }

    private static byte[] ReadFixtureRequest(string fixture, SurlServer server, string location)
    {
        using var stream = typeof(UpstreamCurlResumesAnUploadToSurlTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var recorded = Encoding.Latin1.GetString(memory.ToArray())
            .Replace(RecordedUploadPath, location, StringComparison.Ordinal);
        var replayed = Regex.Replace(recorded, @"Host: 127\.0\.0\.1:\d+", $"Host: 127.0.0.1:{server.BoundUrl.Port}", RegexOptions.None, TimeSpan.FromSeconds(5));

        return Encoding.Latin1.GetBytes(replayed);
    }

    private static string Url(SurlServer server, string path) => $"http://127.0.0.1:{server.BoundUrl.Port}{path}";

    private static SurlServerOptions ServerOptions()
    {
        var options = new SurlServerOptions { RecordExchanges = true, AllowAnonymous = true, AllowUploads = true, ResumableUploads = true };
        options.ListenUrls.Add("http://127.0.0.1:0");

        return options;
    }

    private async Task<SurlServer> StartAsync() => await SurlServer.StartAsync(ServerOptions(), TestContext.CancellationToken);

    private async Task<CurlResult> PatchTusAsync(SurlServer server, string location, int offset, byte[] body)
    {
        var file = await WriteBodyAsync(body);

        return await SendWithCurlAsync(
            server, "-X", "PATCH", "-H", "Tus-Resumable: 1.0.0", "-H", "Content-Type: application/offset+octet-stream",
            "-H", "Upload-Offset: " + offset, "--data-binary", "@" + file, Url(server, location));
    }

    // Runs the pinned curl once, writing its response head to a file so the status line and every header are read back.
    private async Task<CurlResult> SendWithCurlAsync(SurlServer server, params string[] curlArguments)
    {
        _ = server;
        var headerFile = Path.Combine(NewFolder(), "head.txt");
        string[] arguments = ["-sS", "--http1.1", "-D", headerFile, "-o", NullDevice, .. curlArguments];

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, arguments);

        var head = File.Exists(headerFile) ? await File.ReadAllTextAsync(headerFile, Encoding.Latin1, TestContext.CancellationToken) : "";

        return CurlResult.From(result.ExitCode ?? -1, result.StandardError, head);
    }

    private async Task<string> WriteBodyAsync(byte[] body)
    {
        var file = Path.Combine(NewFolder(), "part.bin");
        await File.WriteAllBytesAsync(file, body, TestContext.CancellationToken);

        return file;
    }

    private async Task<Answer> ReplayAsync(SurlServer server, string fixture, string location)
    {
        var request = ReadFixtureRequest(fixture, server, location);
        var isHead = Encoding.Latin1.GetString(request).StartsWith("HEAD ", StringComparison.Ordinal);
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
            var count = await ReadOrZeroWhenResetAsync(stream, buffer);
            if (count == 0)
            {
                break;
            }

            received.AddRange(buffer.AsSpan(0, count));
            expectedLength = ExpectedAnswerLength(Encoding.Latin1.GetString([.. received]), isHead);
        }

        return Answer.From([.. received]);
    }

    // A cut request is answered by a reset, which the replay reads as an answer of no bytes.
    private async Task<int> ReadOrZeroWhenResetAsync(NetworkStream stream, byte[] buffer)
    {
        try
        {
            return await stream.ReadAsync(buffer, TestContext.CancellationToken);
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private static int ExpectedAnswerLength(string answerSoFar, bool isHead)
    {
        var interim = InterimLength(answerSoFar);
        var final = answerSoFar[interim..];
        var separator = final.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (separator < 0)
        {
            return int.MaxValue;
        }

        var lengthField = final[..separator].Split("\r\n")
            .FirstOrDefault(line => line.StartsWith("Content-Length: ", StringComparison.OrdinalIgnoreCase));

        return interim + (isHead || lengthField is null ? separator + 4 : separator + 4 + int.Parse(lengthField["Content-Length: ".Length..]));
    }

    // The bytes of the 1xx answers (the draft's 104) that come before the final answer.
    private static int InterimLength(string text)
    {
        var length = 0;
        while (text[length..].StartsWith("HTTP/1.1 1", StringComparison.Ordinal))
        {
            var separator = text.IndexOf("\r\n\r\n", length, StringComparison.Ordinal);
            if (separator < 0)
            {
                break;
            }

            length = separator + 4;
        }

        return length;
    }

    private string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "surl-upload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        disposables.Add(new FolderRemover(folder));

        return folder;
    }

    // The status of the last response curl printed (an interim 1xx block is dropped) and that block's headers.
    private sealed record CurlResult(int ExitCode, string StandardError, string Status, Dictionary<string, string> Headers)
    {
        public static CurlResult From(int exitCode, string standardError, string head)
        {
            var blocks = head.Split("\r\n\r\n", StringSplitOptions.RemoveEmptyEntries);
            var lines = blocks.Length == 0 ? [] : blocks[^1].Split("\r\n");
            var status = lines.Length == 0 ? "" : lines[0].Split(' ')[1];
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines.Skip(1))
            {
                var colon = line.IndexOf(':', StringComparison.Ordinal);
                headers[line[..colon]] = line[(colon + 1)..].Trim();
            }

            return new CurlResult(exitCode, standardError, status, headers);
        }

        public string Header(string name) => Headers.TryGetValue(name, out var value) ? value : "";
    }

    private sealed record Answer(string[] Head, byte[] Body)
    {
        public string Text => string.Join("\r\n", Head);

        public int Status => int.Parse(Head[0].Split(' ')[1]);

        public string Header(string name)
        {
            var line = Head.Skip(1).FirstOrDefault(candidate => candidate.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase));

            return line is null ? "" : line[(name.Length + 1)..].Trim();
        }

        public static Answer From(byte[] output)
        {
            var interim = InterimLength(Encoding.Latin1.GetString(output));
            output = output[interim..];
            var text = Encoding.Latin1.GetString(output);
            var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (separator < 0)
            {
                return new Answer([text], []);
            }

            return new Answer(text[..separator].Split("\r\n"), output[(separator + 4)..]);
        }
    }

    private sealed class FolderRemover(string folder) : IDisposable
    {
        public void Dispose() => Directory.Delete(folder, recursive: true);
    }
}
