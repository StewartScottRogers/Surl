using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl 8.21.0 downloads a file that <c>drop;after-bytes=N;close=graceful</c> or
/// <c>close=reset</c> cuts short (ADR-0188 decision 2, measured by BL-1618): HTTP/1.1 with a <c>Content-Length</c>, FTP
/// <c>RETR</c>, and each over TLS. HTTP/1.1 chunked cannot be served by surl's own file server (it answers files with a
/// <c>Content-Length</c>), so that case is cut by a loopback server in this file that does what the graceful cut does to the
/// bytes: sends a prefix, then closes (with <c>close_notify</c> over TLS). Each test pins curl's exit
/// code and that the bytes it kept are a non-empty strict prefix of the file. Inconclusive where no pinned build is
/// installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlMeetsASurlCutDownloadTests
{
    // CURLE_PARTIAL_FILE and CURLE_RECV_ERROR, measured 2026-11-23 with curl 8.21.0 (ADR-0188 amendment 1).
    private const int PartialFile = 18;
    private const int ReceiveFailure = 56;
    private const int SendFailure = 55; // CURLE_SEND_ERROR
    private const int FileLength = 40_000;
    private const long CutAfterBytes = 12_000;
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("graceful", "http")]
    [DataRow("reset", "http")]
    [DataRow("graceful", "ftp")]
    [DataRow("reset", "ftp")]
    [DataRow("graceful", "ftps")]
    [DataRow("reset", "ftps")]
    public async Task Download_CutAfterBytes_ExitsAsMeasured(string close, string scheme) =>
        await AssertCutExitsAsync(close, scheme, close == "graceful" ? PartialFile : ReceiveFailure);

    // Over HTTPS the exit code depends on the TLS library of each pinned build (BL-1619, BL-1620, ADR-0188 amendments
    // 2 and 3). Schannel (Windows) reports each cut one way every run. The OpenSSL builds (Linux, macOS) report a cut
    // as a failed send (55) or a failed receive (56, or 18 for the graceful cut) according to whether curl is inside a
    // TLS write or a TLS read when the cut lands, so each asserts the set measured by CI run 45211169210 and no wider.
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [DataRow("graceful", PartialFile)]
    [DataRow("reset", ReceiveFailure)]
    public async Task DownloadOverHttps_CutAfterBytes_OnWindows_ExitsAsMeasured(string close, int exitCode) =>
        await AssertCutExitsAsync(close, "https", exitCode);

    [TestMethod]
    [OSCondition(OperatingSystems.OSX)]
    [DataRow("graceful")]
    [DataRow("reset")]
    public async Task DownloadOverHttps_CutAfterBytes_OnMacOs_ExitsAsMeasured(string close) =>
        await AssertCutExitsAsync(close, "https", close == "graceful" ? [PartialFile, SendFailure] : [SendFailure, ReceiveFailure]);

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [DataRow("graceful")]
    [DataRow("reset")]
    public async Task DownloadOverHttps_CutAfterBytes_OnLinux_ExitsAsMeasured(string close) =>
        await AssertCutExitsAsync(close, "https", close == "graceful" ? [PartialFile, SendFailure] : [SendFailure, ReceiveFailure]);
    private async Task AssertCutExitsAsync(string close, string scheme, params int[] allowedExitCodes)
    {
        var content = Content();
        var attempt = await RunCutAttemptAsync(close, scheme, content);
        if (attempt.CutEvent is null)
        {
            // No exchange got as far as the cut, so curl never reached the fault rule (BL-2517: seen once on
            // win-arm64). The first attempt's whole story goes to the log, then one fresh server is tried; a
            // second miss fails the test with both stories, so the cause is named, not hidden.
            TestContext.WriteLine($"Attempt 1 never reached the cut: {attempt.Story}");
            var second = await RunCutAttemptAsync(close, scheme, content);
            Assert.IsNotNull(second.CutEvent, $"{scheme} {close}: the cut was never applied twice. First: {attempt.Story} Second: {second.Story}");
            attempt = second;
        }

        AssertKeptAPrefix(content, attempt.Result.StandardOutput, mustKeepSome: close == "graceful");
        Assert.IsTrue(Array.IndexOf(allowedExitCodes, attempt.Result.ExitCode) >= 0, $"{scheme} {close}: exit {attempt.Result.ExitCode} is not one of [{string.Join(", ", allowedExitCodes)}]; kept {attempt.Result.StandardOutput.Length}; {attempt.Result.StandardError}");
    }

    private sealed record CutAttempt(UpstreamCurlRunResult Result, SurlEvent? CutEvent, string Story);

    private async Task<CutAttempt> RunCutAttemptAsync(string close, string scheme, byte[] content)
    {
        var options = new SurlServerOptions { RecordExchanges = true, AllowAnonymous = true, SelfSigned = scheme is "https" or "ftps" };
        options.ListenUrls.Add($"{scheme}://127.0.0.1:0");
        options.Files["big.bin"] = content;
        options.Faults.Add(SurlFault.DropConnection() with
        {
            AfterBytes = CutAfterBytes,
            Close = close == "graceful" ? FaultClose.Graceful : FaultClose.Reset,
        });
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);
        var bound = server.BoundUrls.Single();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "-k", "-o", "-", $"{scheme}://{bound.Host}:{bound.Port}/big.bin");

        // curl has exited when RunAsync returns, so every event it caused is published or about to be: the
        // server applies a cut, at the latest, after its 2-second lingering close.
        SurlEvent? cutEvent = null;
        try
        {
            cutEvent = await server.WaitForEventAsync(new SurlEventQuery { Kind = SurlEventKind.FaultApplied }, WaitLimit, TestContext.CancellationToken);
        }
        catch (TimeoutException)
        {
            // Reported through the story below.
        }

        var events = server.FindEvents(new SurlEventQuery());
        var story = $"curl exited with {result.ExitCode} (exited: {!result.TimedOut}); curl stderr: {result.StandardError}; kept {result.StandardOutput.Length} bytes; the server recorded {events.Count} events: [{string.Join("; ", events)}].";
        return new CutAttempt(result, cutEvent, story);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DownloadChunked_ClosedGracefullyBeforeTheLastChunk_ExitsPartialFile(bool overTls)
    {
        var content = Content();
        using var authority = TestCertificateAuthority.Create();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var served = ServeChunkedAsync(listener, content, graceful: true, overTls ? authority : null);
        var scheme = overTls ? "https" : "http";

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "-k", "-o", "-", $"{scheme}://127.0.0.1:{port}/big.bin");
        await served;

        AssertKeptAPrefix(content, result.StandardOutput, mustKeepSome: true);
        Assert.AreEqual(PartialFile, result.ExitCode, $"{scheme} chunked graceful: kept {result.StandardOutput.Length}; {result.StandardError}");
    }

    private static void AssertKeptAPrefix(byte[] content, byte[] kept, bool mustKeepSome)
    {
        Assert.IsTrue((kept.Length > 0 || !mustKeepSome) && kept.Length < content.Length, $"kept {kept.Length} of {content.Length}");
        CollectionAssert.AreEqual(content.AsSpan(0, kept.Length).ToArray(), kept);
    }

    private static byte[] Content() => [.. Enumerable.Range(0, FileLength).Select(index => (byte)('a' + (index % 26)))];

    private async Task ServeChunkedAsync(TcpListener listener, byte[] content, bool graceful, TestCertificateAuthority? authority)
    {
        using var client = await listener.AcceptTcpClientAsync(TestContext.CancellationToken);
        Stream stream = client.GetStream();
        SslStream? tls = null;
        if (authority is not null)
        {
            tls = new SslStream(stream);
            using var pem = X509Certificate2.CreateFromPemFile(authority.ServerCertificateFile, authority.ServerKeyFile);
            using var certificate = X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pfx), null);
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, TestContext.CancellationToken);
            stream = tls;
        }

        var buffer = new byte[4096];
        var request = new StringBuilder();
        while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, TestContext.CancellationToken);
            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nContent-Type: application/octet-stream\r\n\r\n"), TestContext.CancellationToken);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"{CutAfterBytes:x}\r\n"), TestContext.CancellationToken);
        await stream.WriteAsync(content.AsMemory(0, (int)CutAfterBytes), TestContext.CancellationToken);
        await stream.FlushAsync(TestContext.CancellationToken);
        if (graceful)
        {
            if (tls is not null)
            {
                await tls.ShutdownAsync();
            }

            client.Client.Shutdown(SocketShutdown.Send);
            _ = await stream.ReadAsync(buffer, TestContext.CancellationToken);
        }
        else
        {
            client.Client.LingerState = new LingerOption(true, 0);
        }
    }
}
