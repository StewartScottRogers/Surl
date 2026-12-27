using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build meets the HTTP/2 limits of ADR-0081 decision 7 on a live,
/// in-process <c>surl</c>: an upload past <c>--max-filesize</c>, and a connection idle past
/// <c>--idle-timeout</c>. It cannot be made to cause <c>FRAME_SIZE_ERROR</c> or
/// <c>FLOW_CONTROL_ERROR</c>, so those cases show it keeping to Surl's frame size and windows.
/// Every exit code was measured 2026-12-26 (BL-3032; ADR-0081, "Amendment 1"). Runs the builds
/// <see cref="UpstreamCurlFetchesFromSurlOverHttp2Tests"/> runs, and is inconclusive where the
/// build is not installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlMeetsSurlHttp2LimitsTests
{
    // stunnel/static-curl's build of upstream curl's tag 8.21.0: the Windows build HTTP/2 is
    // measured with (ADR-0081, decision 1).
    private const string Http2WindowsBuildSha256 = "589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648";

    // RFC 9113's initial SETTINGS_MAX_FRAME_SIZE, which surl keeps (ADR-0081, decision 5).
    private const int MaxFrameSize = 16384;

    private const byte DataFrameType = 0x0;
    private const byte ContinuationFrameType = 0x9;
    private const int FrameHeaderLength = 9;
    private const int PrefaceLength = 24;

    // Sixteen times the initial flow-control window of 65,535 bytes (RFC 9113, section 6.9.2).
    private static readonly byte[] Upload = [.. Enumerable.Range(0, 1_048_576).Select(index => (byte)(index % 251))];

    private static readonly byte[] Hello = "hello from surl\n"u8.ToArray();

    private static readonly string Credentials = $"{AccountsFile.User}:{AccountsFile.Password}";

    public TestContext TestContext { get; set; } = null!;

    private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    // With the length declared, surl answers 413 before reading the body; without it
    // (-H "Content-Length:"), once DATA passes the limit. curl stops sending and exits 0, or 22
    // with -f.
    [TestMethod]
    [DataRow(true, false, 0)]
    [DataRow(true, true, 22)]
    [DataRow(false, false, 0)]
    [DataRow(false, true, 22)]
    public async Task Upload_PastMaxFilesize_IsAnswered413AndNothingIsStored(bool declaresLength, bool fails, int expectedExitCode)
    {
        using var upload = await UploadFile.WriteAsync(Upload, TestContext.CancellationToken);
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await StartSurlAsync(
            "https", "-v", "--self-signed", "--allow-uploads", "--max-filesize", "1000", "--user-file", accounts.Path);
        string[] length = declaresLength ? [] : ["-H", "Content-Length:"];
        string[] fail = fails ? ["-f"] : [];

        var result = await RunUpstreamCurlAsync(
            [.. length, .. fail, "-sS", "-k", "-u", Credentials, "-T", upload.Path, "-o", NullDevice, "-w", "%{response_code} %{http_version}", surl.UrlOf("up.bin")]);

        Assert.AreEqual(expectedExitCode, result.ExitCode, result.StandardError + surl.Log);
        Assert.AreEqual("413 2", Encoding.ASCII.GetString(result.StandardOutput), result.StandardError);
        await surl.WaitForLogAsync(declaresLength ? "-byte body is past the upload limit" : "the chunked body went past the upload limit", TestContext.CancellationToken);
        AssertOnlyTheServedFileIsLeft(surl);
    }

    // The relay passes on the first 65,536 bytes curl sends and no more, so the upload stalls part
    // way. curl, waiting for window, reads surl's GOAWAY NO_ERROR, which names its unfinished
    // stream, and exits 16 with no status.
    [TestMethod]
    public async Task Upload_StalledPastIdleTimeout_ExitsHttp2ErrorAndNothingIsStored()
    {
        using var upload = await UploadFile.WriteAsync(Upload, TestContext.CancellationToken);
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await StartSurlAsync(
            "http", "-v", "--allow-plaintext-auth", "--allow-uploads", "--idle-timeout", "2", "--user-file", accounts.Path);
        using var relay = StallingRelay.Start(surl.BaseUrl, 65_536, TestContext.CancellationToken);

        var result = await RunUpstreamCurlAsync(
            "-sS", "-v", "--http2-prior-knowledge", "-u", Credentials, "-T", upload.Path, "-o", NullDevice, "-w", "%{response_code}",
            new Uri(relay.BaseUrlFor(surl.BaseUrl), "up.bin").AbsoluteUri);

        Assert.AreEqual(16, result.ExitCode, result.StandardError);
        Assert.AreEqual("000", Encoding.ASCII.GetString(result.StandardOutput), result.StandardError);
        StringAssert.Contains(result.StandardError, "* received GOAWAY, error=0, last_stream=1");
        await surl.WaitForLogAsync("no byte moved for the idle timeout of 2 s", TestContext.CancellationToken);
        AssertOnlyTheServedFileIsLeft(surl);
    }

    // Between two transfers --rate keeps the connection idle past the timeout. curl finds the
    // GOAWAY when it comes back to it, opens a new connection and exits 0.
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.OSX)]
    public async Task Get_ConnectionIdlePastIdleTimeoutBetweenTransfers_ReadsTheGoAwayOpensANewConnectionAndExitsZero() =>
        StringAssert.Contains(await FetchTwiceAcrossTheIdleTimeoutAsync(), "* received GOAWAY, error=0, last_stream=1");

    // On macOS curl finds the connection closed before it reads the GOAWAY, and does the same (CI run 52053307155).
    [TestMethod]
    [OSCondition(OperatingSystems.OSX)]
    public async Task Get_ConnectionIdlePastIdleTimeoutBetweenTransfersOnMacOs_FindsItDeadOpensANewConnectionAndExitsZero() =>
        StringAssert.Contains(await FetchTwiceAcrossTheIdleTimeoutAsync(), "* Connection 0 seems to be dead");

    // curl has no switch for a longer frame: a field block past the frame size goes out as
    // HEADERS and CONTINUATION frames, so surl's FRAME_SIZE_ERROR is out of its reach.
    [TestMethod]
    public async Task Get_HeaderLongerThanAFrame_IsSplitIntoContinuationsAndServed()
    {
        // '~' has a 13-bit Huffman code, so curl sends the value as it is, one byte each.
        using var header = await UploadFile.WriteAsync(
            Encoding.ASCII.GetBytes("x-long: " + new string('~', 2 * MaxFrameSize)), TestContext.CancellationToken);
        await using var surl = await StartSurlAsync("http");
        await using var relay = ClientBytesRelay.Start(surl.BaseUrl, TestContext.CancellationToken);

        var result = await RunUpstreamCurlAsync(
            "-sS", "--http2-prior-knowledge", "-H", "@" + header.Path, new Uri(relay.BaseUrlFor(surl.BaseUrl), "hello.txt").AbsoluteUri);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
        var frames = await ClientFramesAsync(relay);
        Assert.IsTrue(frames.Any(frame => frame.Type == ContinuationFrameType), "curl sent no CONTINUATION.");
        Assert.AreEqual(MaxFrameSize, frames.Max(frame => frame.Length));
    }

    // curl waits for WINDOW_UPDATE and has no switch to do otherwise: an upload of many windows
    // is stored whole, so surl's FLOW_CONTROL_ERROR is out of its reach.
    [TestMethod]
    public async Task Upload_ManyTimesTheWindow_KeepsToTheWindowsAndFrameSizeAndIsStored()
    {
        using var upload = await UploadFile.WriteAsync(Upload, TestContext.CancellationToken);
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await StartSurlAsync("http", "--allow-plaintext-auth", "--allow-uploads", "--user-file", accounts.Path);
        await using var relay = ClientBytesRelay.Start(surl.BaseUrl, TestContext.CancellationToken);

        var result = await RunUpstreamCurlAsync(
            "-sS", "--http2-prior-knowledge", "-u", Credentials, "-T", upload.Path, "-o", NullDevice, "-w", "%{response_code} %{http_version}",
            new Uri(relay.BaseUrlFor(surl.BaseUrl), "up.bin").AbsoluteUri);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("201 2", Encoding.ASCII.GetString(result.StandardOutput), result.StandardError);
        CollectionAssert.AreEqual(Upload, await File.ReadAllBytesAsync(Path.Combine(surl.ServedDirectory!, "up.bin"), TestContext.CancellationToken));
        var data = (await ClientFramesAsync(relay)).Where(frame => frame.Type == DataFrameType).ToList();
        Assert.AreEqual(Upload.Length, data.Sum(frame => frame.Length));
        Assert.AreEqual(MaxFrameSize, data.Max(frame => frame.Length));
    }

    /// <summary>
    /// Fetches the file twice in one curl run with more than the idle timeout between, asserts that both arrive, each over
    /// a connection of its own, and that surl ended the idle one, and returns what curl's <c>-v</c> wrote.
    /// </summary>
    private async Task<string> FetchTwiceAcrossTheIdleTimeoutAsync()
    {
        await using var surl = await StartSurlAsync("https", "--self-signed", "--idle-timeout", "2");

        var result = await RunUpstreamCurlAsync(
            "-sS", "-v", "-k", "--rate", "12/m", "-w", "[%{response_code} %{http_version} %{num_connects}]",
            surl.UrlOf("hello.txt"), surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual(
            "hello from surl\n[200 2 1]hello from surl\n[200 2 1]", Encoding.ASCII.GetString(result.StandardOutput), result.StandardError);
        await surl.WaitForLogAsync("no byte moved for the idle timeout of 2 s", TestContext.CancellationToken);

        return result.StandardError;
    }

    // The type and payload length of each frame curl sent after the preface on its one connection.
    private async Task<List<(byte Type, int Length)>> ClientFramesAsync(ClientBytesRelay relay)
    {
        await relay.WaitForConnectionsAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        var bytes = relay.Transcript.ToConnections().Single();
        List<(byte Type, int Length)> frames = [];
        for (var offset = PrefaceLength; offset + FrameHeaderLength <= bytes.Length;)
        {
            var length = (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset)) >> 8);
            frames.Add((bytes[offset + 3], length));
            offset += FrameHeaderLength + length;
        }

        return frames;
    }

    private static void AssertOnlyTheServedFileIsLeft(SurlOnLoopback surl) =>
        CollectionAssert.AreEqual(
            new[] { "hello.txt" },
            Directory.EnumerateFiles(surl.ServedDirectory!, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(surl.ServedDirectory!, path))
                .Where(path => path != Path.Combine(".surl", "lock"))
                .ToArray(),
            string.Join(',', Directory.EnumerateFiles(surl.ServedDirectory!, "*", SearchOption.AllDirectories)));

    private Task<SurlOnLoopback> StartSurlAsync(string scheme, params string[] options) =>
        SurlOnLoopback.StartAsync(
            scheme,
            new Dictionary<string, byte[]> { ["hello.txt"] = Hello },
            [],
            options,
            TestContext.CancellationToken);

    private Task<UpstreamCurlRunResult> RunUpstreamCurlAsync(params string[] arguments) =>
        OperatingSystem.IsWindows()
            ? PinnedUpstreamCurl.RunSupplementaryBuildAsync(TestContext, Http2WindowsBuildSha256, arguments)
            : PinnedUpstreamCurl.RunAsync(TestContext, arguments);

    /// <summary>A file of given bytes under the temporary directory, deleted when disposed.</summary>
    private sealed class UploadFile : IDisposable
    {
        private UploadFile(string path) => Path = path;

        public string Path { get; }

        public static async Task<UploadFile> WriteAsync(byte[] contents, CancellationToken cancellationToken)
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"surl-conformance-upload-{Guid.NewGuid():N}.bin");
            await File.WriteAllBytesAsync(path, contents, cancellationToken);
            return new UploadFile(path);
        }

        public void Dispose() => File.Delete(Path);
    }

    /// <summary>
    /// A loopback relay for one connection that passes on only the first bytes the client sends and
    /// reads and drops the rest, so <c>surl</c> sees a client that went quiet. Everything surl
    /// sends reaches the client.
    /// </summary>
    private sealed class StallingRelay : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);

        private StallingRelay() => listener.Start();

        public static StallingRelay Start(Uri surlBaseUrl, int bytesPassedOn, CancellationToken cancellationToken)
        {
            var relay = new StallingRelay();
            _ = relay.RelayAsync(surlBaseUrl, bytesPassedOn, cancellationToken);
            return relay;
        }

        public Uri BaseUrlFor(Uri surlBaseUrl) =>
            new UriBuilder(surlBaseUrl) { Port = ((IPEndPoint)listener.LocalEndpoint).Port }.Uri;

        public void Dispose() => listener.Dispose();

        private async Task RelayAsync(Uri surlBaseUrl, int bytesPassedOn, CancellationToken cancellationToken)
        {
            using var client = await listener.AcceptTcpClientAsync(cancellationToken);
            using var server = new TcpClient();
            await server.ConnectAsync(IPAddress.Parse(surlBaseUrl.Host), surlBaseUrl.Port, cancellationToken);
            await Task.WhenAll(
                CopyAsync(client.Client, server.Client, bytesPassedOn, cancellationToken),
                CopyAsync(server.Client, client.Client, int.MaxValue, cancellationToken));
        }

        private static async Task CopyAsync(Socket from, Socket to, int bytesPassedOn, CancellationToken cancellationToken)
        {
            var buffer = new byte[16384];
            try
            {
                int read;
                while ((read = await from.ReceiveAsync(buffer, SocketFlags.None, cancellationToken)) > 0)
                {
                    var passed = Math.Min(read, bytesPassedOn);
                    bytesPassedOn -= passed;
                    await to.SendAsync(buffer.AsMemory(0, passed), SocketFlags.None, cancellationToken);
                }

                to.Shutdown(SocketShutdown.Send);
            }
            catch (SocketException)
            {
                // A side that resets ends its direction.
            }
        }
    }
}
