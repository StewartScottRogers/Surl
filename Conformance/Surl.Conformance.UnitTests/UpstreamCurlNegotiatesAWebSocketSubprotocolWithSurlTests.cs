using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace Surl.Conformance;

/// <summary>
/// Pinned upstream curl 8.21.0 negotiates a WebSocket subprotocol with a live, in-process <c>surl --ws-subprotocol</c>
/// (ADR-0225; BL-2771). The handshake is RFC 6455 sections 1.9, 4.1 and 4.2.2: curl sends <c>Sec-WebSocket-Protocol</c> only
/// when given <c>-H</c> (or <c>CURLOPT_HTTPHEADER</c>), and surl's <c>101</c> names the first offered name it serves, or no
/// subprotocol. The upgrade requests curl sent were recorded with <c>Record-CurlExchange.ps1</c> on 2026-12-12
/// (Fixtures/README.md) and are checked whole here (only the port and <c>Sec-WebSocket-Key</c> replaced), then replayed over a
/// socket. The curl tool sends no frames, so a libcurl program run by <c>Run-LibcurlWebSocketScript.cs</c> sends the
/// graphql-transport-ws <c>connection_init</c> (graphql-ws PROTOCOL.md) and receives <c>connection_ack</c>. Inconclusive where
/// no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlNegotiatesAWebSocketSubprotocolWithSurlTests
{
    // CURLE_HTTP_RETURNED_ERROR: curl ends a WebSocket transfer whose answer is not 101 with it.
    private const int HttpReturnedError = 22;

    // Run-LibcurlWebSocketScript.cs exits 4, printing "Inconclusive: ...", when no libcurl is pinned
    // for this platform, as on Linux and macOS, whose static builds carry no shared library.
    private const int NoPinnedLibcurlForThisPlatform = 4;

    private static readonly string[] ServedNames = ["--ws-subprotocol", "v12.stomp", "--ws-subprotocol", "graphql-transport-ws"];

    private readonly List<string> files = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DeleteFiles()
    {
        foreach (var file in files)
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public async Task OfferOfAServedName_CurlExitsZeroAndTheHandshakeNamesIt()
    {
        await using var surl = await StartSurlAsync(["--idle-timeout", "2"]);

        var run = await RunCurlAsync(surl, "-H", "Sec-WebSocket-Protocol: v12.stomp");

        Assert.AreEqual(0, run.Result.ExitCode, run.Result.StandardError + surl.Log);
        Assert.AreEqual("v12.stomp", run.Header("Sec-WebSocket-Protocol"));
        Assert.AreEqual("101", run.Status);
    }

    [TestMethod]
    public async Task OfferListWithAnUnservedNameFirst_CurlExitsZeroAndTheHandshakeNamesTheFirstServedOne()
    {
        await using var surl = await StartSurlAsync(["--idle-timeout", "2"]);

        var run = await RunCurlAsync(surl, "-H", "Sec-WebSocket-Protocol: mqtt, v12.stomp");

        Assert.AreEqual(0, run.Result.ExitCode, run.Result.StandardError + surl.Log);
        Assert.AreEqual("v12.stomp", run.Header("Sec-WebSocket-Protocol"));
    }

    [TestMethod]
    public async Task NoOffer_CurlExitsZeroAndTheHandshakeNamesNoSubprotocol()
    {
        await using var surl = await StartSurlAsync(["--idle-timeout", "2"]);

        var run = await RunCurlAsync(surl);

        Assert.AreEqual(0, run.Result.ExitCode, run.Result.StandardError + surl.Log);
        Assert.AreEqual("101", run.Status);
        Assert.AreEqual("", run.Header("Sec-WebSocket-Protocol"));
    }

    [TestMethod]
    public async Task UnservedOffer_CurlExitsZeroAndTheHandshakeNamesNoSubprotocol()
    {
        await using var surl = await StartSurlAsync(["--idle-timeout", "2"]);

        var run = await RunCurlAsync(surl, "-H", "Sec-WebSocket-Protocol: mqtt");

        Assert.AreEqual(0, run.Result.ExitCode, run.Result.StandardError + surl.Log);
        Assert.AreEqual("101", run.Status);
        Assert.AreEqual("", run.Header("Sec-WebSocket-Protocol"));
    }

    [TestMethod]
    public async Task UnservedOffer_WithSubprotocolRequired_CurlIsRefusedWith400()
    {
        await using var surl = await StartSurlAsync(["--ws-subprotocol-required"]);

        var run = await RunCurlAsync(surl, "-H", "Sec-WebSocket-Protocol: mqtt");

        Assert.AreEqual(HttpReturnedError, run.Result.ExitCode, run.Result.StandardError);
        StringAssert.Contains(run.Result.StandardError, "Refused WebSocket upgrade: 400");
    }

    [TestMethod]
    public async Task LibcurlOfferingGraphqlTransportWs_SendsConnectionInitAndReceivesConnectionAck()
    {
        await using var surl = await StartSurlAsync([]);

        var run = await RunLibcurlScriptAsync(
            "--header", "Sec-WebSocket-Protocol: graphql-transport-ws", surl.UrlOf(string.Empty),
            "send:TEXT:{\"type\":\"connection_init\"}", "recv");

        if (run.ExitCode == NoPinnedLibcurlForThisPlatform)
        {
            Assert.Inconclusive(run.StandardError.Trim());
        }

        Assert.AreEqual(0, run.ExitCode, run.StandardError + surl.Log);
        StringAssert.Contains(run.StandardOutput, "perform: CURLcode 0 (No error)");
        StringAssert.Contains(run.StandardOutput, "recv: CURLcode 0 (No error), flags TEXT");
        StringAssert.Contains(run.StandardOutput, "connection_ack\\\"");
    }

    [TestMethod]
    public async Task RecordedOffers_ReplayedOverASocket_AreAnsweredWithTheFirstServedNameOrNone()
    {
        await using var surl = await StartSurlAsync(["--idle-timeout", "2"]);

        var one = await ReplayAsync(surl, "ws-subprotocol-offer-one");
        var two = await ReplayAsync(surl, "ws-subprotocol-offer-two");
        var none = await ReplayAsync(surl, "ws-subprotocol-offer-none");
        var unserved = await ReplayAsync(surl, "ws-subprotocol-offer-unserved");

        Assert.StartsWith("HTTP/1.1 101 ", one);
        StringAssert.Contains(one, "Sec-WebSocket-Protocol: v12.stomp\r\n");
        StringAssert.Contains(two, "Sec-WebSocket-Protocol: v12.stomp\r\n");
        Assert.StartsWith("HTTP/1.1 101 ", none);
        Assert.DoesNotContain("Sec-WebSocket-Protocol", none);
        Assert.StartsWith("HTTP/1.1 101 ", unserved);
        Assert.DoesNotContain("Sec-WebSocket-Protocol", unserved);
    }

    [TestMethod]
    public async Task RecordedUnservedOffer_ReplayedOverASocketWithSubprotocolRequired_IsAnswered400()
    {
        await using var surl = await StartSurlAsync(["--ws-subprotocol-required"]);

        var answer = await ReplayAsync(surl, "ws-subprotocol-offer-unserved");

        Assert.StartsWith("HTTP/1.1 400 ", answer);
        Assert.DoesNotContain("101", answer.Split("\r\n")[0]);
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "UpstreamCurlBuilds.json")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("UpstreamCurlBuilds.json was not found above the test assembly.");
    }

    [TestMethod]
    public async Task CurlsUpgradeRequests_AreTheRecordedBytesWhole()
    {
        (string Fixture, string[] Headers)[] cases =
        [
            ("ws-subprotocol-offer-one", ["-H", "Sec-WebSocket-Protocol: v12.stomp"]),
            ("ws-subprotocol-offer-two", ["-H", "Sec-WebSocket-Protocol: mqtt, v12.stomp"]),
            ("ws-subprotocol-offer-none", []),
            ("ws-subprotocol-offer-unserved", ["-H", "Sec-WebSocket-Protocol: mqtt"]),
        ];
        foreach (var (fixture, headers) in cases)
        {
            using var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            var served = ServeOneUpgradeAsync(listener);

            var result = await PinnedUpstreamCurl.RunAsync(TestContext, ["-sS", .. headers, $"ws://127.0.0.1:{port}/"]);
            var request = await served;

            Assert.AreEqual(0, result.ExitCode, result.StandardError);
            Assert.AreEqual(Normalised(ReadFixtureRequest(fixture), port), Normalised(request, port), fixture);
        }
    }

    // Reads curl's upgrade request, answers a 101 and a CLOSE, and returns the request as recorded.
    private async Task<string> ServeOneUpgradeAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync(TestContext.CancellationToken);
        var stream = client.GetStream();
        var request = new StringBuilder();
        var buffer = new byte[4096];
        while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var count = await stream.ReadAsync(buffer, TestContext.CancellationToken);
            request.Append(Encoding.Latin1.GetString(buffer, 0, count));
        }

        var key = Regex.Match(request.ToString(), @"Sec-WebSocket-Key: (\S+)", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value;
        var accept = Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var reply = $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n";
        byte[] answer = [.. Encoding.ASCII.GetBytes(reply), 0x88, 0x00];
        await stream.WriteAsync(answer, TestContext.CancellationToken);

        return request.ToString();
    }
    private static string Normalised(string text, int port) =>
        Regex.Replace(
            Regex.Replace(text, @"Sec-WebSocket-Key: \S+", "Sec-WebSocket-Key: KEY", RegexOptions.None, TimeSpan.FromSeconds(5)),
            @"127\.0\.0\.1:\d+", $"127.0.0.1:{port}", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static string ReadFixtureRequest(string fixture)
    {
        using var stream = typeof(UpstreamCurlNegotiatesAWebSocketSubprotocolWithSurlTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);

        return reader.ReadToEnd();
    }

    private Task<SurlOnLoopback> StartSurlAsync(string[] more) =>
        SurlOnLoopback.StartInMemoryAsync(
            "ws", [.. (more.Contains("--ws-subprotocol-required") ? ["--ws-subprotocol", "v12.stomp"] : ServedNames), "--ws-echo", .. more],
            TestContext.CancellationToken);

    private async Task<CurlRun> RunCurlAsync(SurlOnLoopback surl, params string[] extra)
    {
        var head = Path.Combine(Path.GetTempPath(), "surl-ws-head-" + Guid.NewGuid().ToString("N") + ".txt");
        files.Add(head);
        var result = await PinnedUpstreamCurl.RunAsync(TestContext, ["-sS", "-D", head, .. extra, surl.UrlOf(string.Empty)]);
        var text = File.Exists(head) ? await File.ReadAllTextAsync(head, Encoding.Latin1, TestContext.CancellationToken) : "";

        return new CurlRun(result, text);
    }

    private async Task<string> ReplayAsync(SurlOnLoopback surl, string fixture)
    {
        var request = Regex.Replace(ReadFixtureRequest(fixture), @"127\.0\.0\.1:\d+", $"127.0.0.1:{surl.BaseUrl.Port}", RegexOptions.None, TimeSpan.FromSeconds(5));
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", surl.BaseUrl.Port, TestContext.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.Latin1.GetBytes(request), TestContext.CancellationToken);
        var received = new StringBuilder();
        var buffer = new byte[4096];
        while (!received.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var count = await stream.ReadAsync(buffer, TestContext.CancellationToken);
            if (count == 0)
            {
                break;
            }

            received.Append(Encoding.Latin1.GetString(buffer, 0, count));
        }

        return received.ToString();
    }

    private async Task<ScriptRun> RunLibcurlScriptAsync(params string[] scriptArguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = RepositoryRoot(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { "run", "--file", "FileBasedApps/Run-LibcurlWebSocketScript.cs", "--" }.Concat(scriptArguments))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");
        var output = process.StandardOutput.ReadToEndAsync(TestContext.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.CancellationToken);
        await process.WaitForExitAsync(TestContext.CancellationToken);

        return new ScriptRun(process.ExitCode, await output, await error);
    }

    private sealed record ScriptRun(int ExitCode, string StandardOutput, string StandardError);

    private sealed record CurlRun(UpstreamCurlRunResult Result, string Head)
    {
        public string Status => Head.Split(' ', 3)[1];

        public string Header(string name)
        {
            var line = Head.Split("\r\n").FirstOrDefault(candidate => candidate.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase));

            return line is null ? "" : line[(name.Length + 1)..].Trim();
        }
    }
}
