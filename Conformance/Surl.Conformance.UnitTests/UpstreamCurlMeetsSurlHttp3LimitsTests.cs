using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build meets the HTTP/3 limits of ADR-0082 decision 7 that a curl can
/// reach, is answered <c>H3_VERSION_FALLBACK</c>, and moves to HTTP/3 from an <c>--alt-svc</c>
/// cache a live <c>surl --http3</c> filled (ADR-0082, amendment 8). The build is picked as
/// <see cref="UpstreamCurlFetchesFromSurlOverHttp3Tests"/> picks it: on Windows the static 8.21.0
/// build, on Linux and macOS the reference builds. Inconclusive where that build is not installed.
/// Where surl closes or discards the connection, curl's exit code is asserted on Windows, the one
/// platform it was measured on; elsewhere only that curl failed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlMeetsSurlHttp3LimitsTests
{
    private const string Http3WindowsBuildSha256 = "589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648";

    // curl's -w variables for the status and the HTTP version it spoke: "000 0" for no response.
    private const string StatusAndVersion = "%{response_code} %{http_version}";

    private static readonly byte[] Hello = "hello from surl\n"u8.ToArray();

    private static readonly byte[] Large = new byte[10 * 1024 * 1024];

    private static readonly byte[] Upload = new byte[300_000];

    private static readonly string Credentials = $"{AccountsFile.User}:{AccountsFile.Password}";

    public TestContext TestContext { get; set; } = null!;

    // The declared length is over --max-filesize (content-length) or the DATA passes it (a body
    // from stdin, which declares none): both are answered 413 and nothing is left behind.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Upload_PastMaxFilesize_IsRefusedWith413LeavingNothing(bool declaresLength)
    {
        var file = Path.Combine(Path.GetTempPath(), $"surl-conformance-upload-{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(file, Upload, TestContext.CancellationToken);
        try
        {
            using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
            await using var surl = await StartSurlAsync("--allow-uploads", "--user-file", accounts.Path, "--max-filesize", "1000");

            var result = await RunUpstreamCurlAsync(
                declaresLength ? [] : Upload,
                "-sS", "-k", "--http3-only", "-u", Credentials, "-T", declaresLength ? file : "-", "-o", NullDevice,
                "-w", StatusAndVersion, surl.UrlOf("up.bin"));

            Assert.AreEqual(0, result.ExitCode, result.StandardError);
            Assert.AreEqual("413 3", Output(result), result.StandardError);
            AssertNothingUploaded(surl);
        }
        finally
        {
            File.Delete(file);
        }
    }

    // A curl that reads its upload from stdin (-T -) blocks on the read and sends nothing, so the
    // connection goes idle and surl discards it silently: curl, sending again, is never answered
    // and gives up at its own --max-time.
    [TestMethod]
    public async Task Upload_SilentPastIdleTimeout_IsDiscardedLeavingNoPartialUpload()
    {
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await StartSurlAsync("--allow-uploads", "--user-file", accounts.Path, "--idle-timeout", "2");

        var result = await RunUploadPausingMidwayAsync(surl, "-");

        AssertFailedAsMeasuredOnWindows(28, result);
        Assert.AreEqual("000 0", Output(result), result.StandardError);
        AssertNothingUploaded(surl);
    }

    // With -T . curl reads stdin without blocking and keeps the QUIC connection alive while it
    // waits, so the same pause is no idle connection and the upload is stored.
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task Upload_PausedPastIdleTimeoutByANonBlockingCurl_OnWindows_IsStored()
    {
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await StartSurlAsync("--allow-uploads", "--user-file", accounts.Path, "--idle-timeout", "2");

        var result = await RunUploadPausingMidwayAsync(surl, ".");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("201 3", Output(result), result.StandardError);
        Assert.AreEqual(4000, new FileInfo(Path.Combine(surl.ServedDirectory!, "up.bin")).Length);
    }

    [TestMethod]
    public async Task Get_RequestFieldsPastMaxMessage_IsAnswered431()
    {
        await using var surl = await StartSurlAsync("--max-message", "4000");

        var result = await RunUpstreamCurlAsync(
            [], "-sS", "-k", "--http3-only", "-H", "x-big: " + new string('a', 20_000), "-o", NullDevice,
            "-w", StatusAndVersion, surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("431 3", Output(result), result.StandardError);
    }

    // A TCP connection held open fills the one slot, so curl's QUIC connection is refused with
    // CONNECTION_REFUSED; curl calls that a weird server reply and retries until it times out.
    [TestMethod]
    [DataRow("--max-connections")]
    [DataRow("--max-connections-per-address")]
    public async Task Get_PastTheConnectionLimit_IsRefusedUntilCurlTimesOut(string limit)
    {
        await using var surl = await StartSurlAsync(limit, "1");
        using var held = new TcpClient();
        await held.ConnectAsync("127.0.0.1", surl.BaseUrl.Port, TestContext.CancellationToken);
        await WaitForLogAsync(surl, "Exchange 1 opened");

        var result = await RunUpstreamCurlAsync(
            [], "-sS", "-v", "-k", "--http3-only", "--connect-timeout", "3", "-w", StatusAndVersion, surl.UrlOf("hello.txt"));

        Assert.AreEqual(28, result.ExitCode, result.StandardError);
        Assert.AreEqual("000 0", Output(result), result.StandardError);
        StringAssert.Contains(result.StandardError, "failed: Weird server reply");
        StringAssert.Contains(surl.Log, $"past {limit} 1.");
    }

    // --max-time ends the connection with GOAWAY and CONNECTION_CLOSE H3_NO_ERROR.
    [TestMethod]
    public async Task Download_PastMaxTime_IsCutOffPartWay()
    {
        await using var surl = await StartSurlAsync("--max-time", "2");

        var result = await RunUpstreamCurlAsync(
            [], "-sS", "-k", "--http3-only", "--limit-rate", "200k", "--max-time", "20", "-o", NullDevice,
            "-w", "%{response_code} %{size_download}", surl.UrlOf("large.bin"));

        AssertFailedAsMeasuredOnWindows(56, result);
        AssertCutOffPartWay(result);
    }

    // Stopping surl lets the download run for the shutdown grace and then closes it as --max-time does.
    [TestMethod]
    public async Task Download_SurlStoppedPartWay_IsCutOffAfterTheShutdownGrace()
    {
        // Without a pinned build here the test is inconclusive now, not failed after waiting for a request that never comes.
        _ = await LocateRunnerAsync();
        var surl = await StartSurlAsync();
        var downloading = RunUpstreamCurlAsync(
            [], "-sS", "-k", "--http3-only", "--limit-rate", "200k", "--max-time", "25", "-o", NullDevice,
            "-w", "%{response_code} %{size_download}", surl.UrlOf("large.bin"));
        try
        {
            // The request has reached surl once it has decrypted bytes of the request stream.
            await WaitForLogAsync(surl, "Decrypted bytes received, stream 0");
        }
        finally
        {
            await surl.DisposeAsync();
        }

        var result = await downloading;

        AssertFailedAsMeasuredOnWindows(56, result);
        AssertCutOffPartWay(result);
    }

    // ADR-0082 decision 9: a login bound to the connection is reset H3_VERSION_FALLBACK. Curl does
    // not retry over TCP, with --http3 either: it exits 95 (CURLE_HTTP3).
    [TestMethod]
    [DataRow("--http3-only")]
    [DataRow("--http3")]
    public async Task GetWithNtlm_OverHttp3_EndsOnVersionFallbackWithoutRetryingOverTcp(string version)
    {
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await StartSurlAsync("--auth", "ntlm", "--user-file", accounts.Path);

        // The long happy-eyeballs timeout keeps --http3's race on QUIC (BL-1106).
        var result = await RunUpstreamCurlAsync(
            [], "-sS", "-k", version, "--happy-eyeballs-timeout-ms", "30000", "--ntlm", "-u", Credentials,
            "-w", StatusAndVersion, surl.UrlOf("hello.txt"));

        Assert.AreEqual(95, result.ExitCode, result.StandardError);
        Assert.AreEqual("000 0", Output(result), result.StandardError);
        StringAssert.Contains(result.StandardError, "reset by server (error 0x110 VERSION_FALLBACK)");
    }

    // ADR-0082 decision 6: the answer over TCP carries Alt-Svc, curl writes it to its --alt-svc
    // file, and the next run goes to HTTP/3 without being asked to.
    [TestMethod]
    public async Task GetTwiceWithOneAltSvcFile_SecondRunMovesToHttp3()
    {
        var cache = Path.Combine(Path.GetTempPath(), $"surl-conformance-altsvc-{Guid.NewGuid():N}.txt");
        try
        {
            await using var surl = await StartSurlAsync();
            string[] arguments =
            [
                "-sS", "-k", "--alt-svc", cache, "--happy-eyeballs-timeout-ms", "30000", "-o", NullDevice,
                "-w", StatusAndVersion, surl.UrlOf("hello.txt"),
            ];

            var overTcp = await RunUpstreamCurlAsync([], arguments);
            var port = surl.BaseUrl.Port.ToString(CultureInfo.InvariantCulture);
            StringAssert.Contains(
                await File.ReadAllTextAsync(cache, TestContext.CancellationToken), $"h2 127.0.0.1 {port} h3 127.0.0.1 {port} ");
            var overQuic = await RunUpstreamCurlAsync([], arguments);

            Assert.AreEqual(0, overTcp.ExitCode, overTcp.StandardError);
            Assert.AreEqual("200 2", Output(overTcp));
            Assert.AreEqual(0, overQuic.ExitCode, overQuic.StandardError);
            Assert.AreEqual("200 3", Output(overQuic));
        }
        finally
        {
            File.Delete(cache);
        }
    }

    private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    private static string Output(UpstreamCurlRunResult result) => Encoding.ASCII.GetString(result.StandardOutput);

    private static void AssertFailedAsMeasuredOnWindows(int windowsExitCode, UpstreamCurlRunResult result)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.AreEqual(windowsExitCode, result.ExitCode, result.StandardError);
        }
        else
        {
            Assert.AreNotEqual(0, result.ExitCode, result.StandardError);
        }
    }

    private static void AssertCutOffPartWay(UpstreamCurlRunResult result)
    {
        var written = Output(result).Split(' ');
        Assert.AreEqual("200", written[0], result.StandardError);
        var downloaded = long.Parse(written[1], CultureInfo.InvariantCulture);
        Assert.IsTrue(downloaded > 0 && downloaded < Large.Length, $"downloaded {downloaded}");
    }

    private static void AssertNothingUploaded(SurlOnLoopback surl) =>
        CollectionAssert.AreEquivalent(
            new[] { "hello.txt", "large.bin" },
            Directory.GetFiles(surl.ServedDirectory!).Select(Path.GetFileName).ToArray());

    private async Task WaitForLogAsync(SurlOnLoopback surl, string text)
    {
        for (var attempt = 0; attempt < 500 && !surl.Log.Contains(text, StringComparison.Ordinal); attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.CancellationToken);
        }

        StringAssert.Contains(surl.Log, text);
    }

    private Task<SurlOnLoopback> StartSurlAsync(params string[] options) =>
        SurlOnLoopback.StartAsync(
            "https",
            new Dictionary<string, byte[]> { ["hello.txt"] = Hello, ["large.bin"] = Large },
            [],
            ["-v", "--self-signed", "--http3", .. options],
            TestContext.CancellationToken);

    private async Task<UpstreamCurlRunner> LocateRunnerAsync()
    {
        var pins = UpstreamCurlBuildPins.Parse(await File.ReadAllTextAsync(
            Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName), TestContext.CancellationToken));
        var locator = new UpstreamCurlLocator(new FileSystemUpstreamCurlFileAccess());
        var location = OperatingSystem.IsWindows()
            ? locator.Locate(
                [.. pins.Where(pin => pin.Sha256 == Http3WindowsBuildSha256)],
                UpstreamCurlLocator.CurrentPlatform,
                UpstreamCurlBuildRole.Supplementary)
            : locator.Locate(pins, UpstreamCurlLocator.CurrentPlatform);
        if (!location.IsAvailable)
        {
            Assert.Inconclusive(location.Message);
        }

        return new UpstreamCurlRunner(location, TimeSpan.FromSeconds(30), TimeProvider.System);
    }

    private async Task<UpstreamCurlRunResult> RunUpstreamCurlAsync(byte[] standardInput, params string[] arguments)
    {
        var runner = await LocateRunnerAsync();
        var result = await runner.RunAsync(arguments, standardInput, TestContext.CancellationToken);
        TestContext.WriteLine($"curl {string.Join(' ', arguments)}: {result}");
        Assert.IsFalse(result.TimedOut, $"{result}; stderr: {result.StandardError}");
        return result;
    }

    // The runner writes stdin all at once, so this starts the verified build itself: 2,000 bytes,
    // a pause of five seconds (past --idle-timeout 2), 2,000 more, then the end of the input.
    private async Task<UpstreamCurlRunResult> RunUploadPausingMidwayAsync(
        SurlOnLoopback surl, string uploadFrom)
    {
        var runner = await LocateRunnerAsync();
        using var curl = Process.Start(runner.CreateStartInfo(
            ["-sS", "-k", "--http3-only", "--max-time", "10", "-u", Credentials, "-T", uploadFrom, "-o", NullDevice,
                "-w", StatusAndVersion, surl.UrlOf("up.bin")]))!;
        using var output = new MemoryStream();
        var copying = curl.StandardOutput.BaseStream.CopyToAsync(output, TestContext.CancellationToken);
        var error = curl.StandardError.ReadToEndAsync(TestContext.CancellationToken);
        try
        {
            var stdin = curl.StandardInput.BaseStream;
            await stdin.WriteAsync(new byte[2000], TestContext.CancellationToken);
            await stdin.FlushAsync(TestContext.CancellationToken);
            await Task.Delay(TimeSpan.FromSeconds(5), TestContext.CancellationToken);
            await UpstreamCurlRunner.WriteStandardInputAsync(curl.StandardInput, new byte[2000], TestContext.CancellationToken);
            await curl.WaitForExitAsync(TestContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken);
        }
        finally
        {
            if (!curl.HasExited)
            {
                curl.Kill();
            }
        }

        await copying;
        var result = UpstreamCurlRunResult.Exited(runner.Build, curl.ExitCode, output.ToArray(), await error);
        TestContext.WriteLine($"curl -T {uploadFrom}: {result}; stderr: {result.StandardError}");
        return result;
    }
}
