using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build gets an OAuth 2.0 token from a live, in-process <c>surl --oauth2-client app:s3cret</c> on
/// <c>https</c> and calls the server with it (ADR-0211 decision 3; BL-2631). Upstream curl 8.21.0 has no OAuth 2.0
/// client option, so each request is made with generic options: <c>-u app:s3cret -d grant_type=client_credentials</c>
/// (Basic client authentication, RFC 6749 section 2.3.1), and <c>--oauth2-bearer</c> (RFC 6750 section 2.1). The cases
/// check curl's exit code, the answer's status and body, and that the file is served to the Bearer call. The requests
/// curl sends were recorded with <c>Record-CurlExchange.ps1</c> on 2026-12-11 (Fixtures/README.md) and are replayed
/// byte for byte over TLS to show that <c>surl</c> reads them as RFC 6749 section 2.3.1 says: Basic credentials and
/// <c>client_id</c> with <c>client_secret</c> in the body each get a token. A wrong secret is <c>401</c>
/// <c>invalid_client</c> with a Basic challenge; curl exits 0, and 22 with <c>-f</c>. Inconclusive where no pinned build
/// is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlGetsAnOAuth2TokenFromSurlTests
{
    private static readonly byte[] ServedFile = "served to a Bearer token\n"u8.ToArray();

    private readonly List<IDisposable> disposables = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DisposeAuthorities()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    [TestMethod]
    public async Task ClientCredentialsRequestWithBasicAuthentication_ExitsZeroWithABearerToken()
    {
        await using var surl = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--ssl-no-revoke", "--cacert", CaFile, "-w", "\n%{http_code}",
            "-u", "app:s3cret", "-d", "grant_type=client_credentials", surl.UrlOf("oauth2/token"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (body, status) = SplitBodyAndStatus(result.StandardOutput);
        Assert.AreEqual("200", status);
        using var token = JsonDocument.Parse(body);
        Assert.AreEqual("Bearer", token.RootElement.GetProperty("token_type").GetString());
        Assert.AreEqual(3600, token.RootElement.GetProperty("expires_in").GetInt32());
        Assert.HasCount(43, token.RootElement.GetProperty("access_token").GetString()!);
    }

    [TestMethod]
    public async Task OAuth2BearerCallWithTheIssuedToken_ExitsZeroAndWritesTheServedFile()
    {
        await using var surl = await StartAsync();
        var accessToken = await GetTokenWithCurlAsync(surl);

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--ssl-no-revoke", "--cacert", CaFile, "--oauth2-bearer", accessToken, "-w", "%{http_code}", "-o", "-",
            surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(ServedFile.Concat("200"u8.ToArray()).ToArray(), result.StandardOutput);
    }

    [TestMethod]
    public async Task OAuth2BearerCallWithAnUnknownToken_ExitsZeroWithAnUnauthorizedAnswer()
    {
        await using var surl = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--ssl-no-revoke", "--cacert", CaFile, "--oauth2-bearer", "never-issued", "-w", "%{http_code}", "-o", "-",
            surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("401 Unauthorized\n401", Encoding.UTF8.GetString(result.StandardOutput));
    }

    [TestMethod]
    public async Task ClientCredentialsRequestWithAWrongSecret_ExitsZeroWithInvalidClient()
    {
        await using var surl = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--ssl-no-revoke", "--cacert", CaFile, "-i",
            "-u", "app:wrong", "-d", "grant_type=client_credentials", surl.UrlOf("oauth2/token"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var answer = Encoding.UTF8.GetString(result.StandardOutput);
        // curl negotiates HTTP/2 by ALPN on Linux and macOS and HTTP/1.1 on the Schannel build (ADR-0081), so the
        // version, the status line's spacing and the header-name case are not what this case pins.
        Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(answer.Split("\r\n")[0], @"^HTTP/(1\.1|2) 401\b"), answer);
        StringAssert.Contains(answer, "WWW-Authenticate: Basic realm=\"oauth2\"", StringComparison.OrdinalIgnoreCase);
        StringAssert.Contains(answer, "\"error\":\"invalid_client\"");
        Assert.DoesNotContain("wrong", answer.Split("\r\n\r\n")[1]);
    }

    [TestMethod]
    public async Task ClientCredentialsRequestWithAWrongSecretAndFail_Exits22()
    {
        await using var surl = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "-f", "--ssl-no-revoke", "--cacert", CaFile,
            "-u", "app:wrong", "-d", "grant_type=client_credentials", surl.UrlOf("oauth2/token"));

        Assert.AreEqual(22, result.ExitCode, result.StandardError);
        Assert.IsEmpty(result.StandardOutput);
    }

    [TestMethod]
    [DataRow("oauth2-token-basic")]
    [DataRow("oauth2-token-body")]
    public async Task RecordedTokenRequest_IsReadAsClientAuthenticationAndGetsAToken(string fixture)
    {
        await using var surl = await StartAsync();

        var answer = await ReplayAsync(surl, ReadFixtureRequest(fixture, surl));

        StringAssert.StartsWith(answer, "HTTP/1.1 200");
        StringAssert.Contains(answer, "Content-Type: application/json;charset=UTF-8");
        StringAssert.Contains(answer, "Cache-Control: no-store");
        StringAssert.Contains(answer, "\"token_type\":\"Bearer\"");
        StringAssert.Contains(answer, "\"access_token\":\"");
    }

    [TestMethod]
    public async Task RecordedBearerCall_WithTheRecordedTokenReplacedByAnIssuedOne_IsAcceptedAsALogin()
    {
        await using var surl = await StartAsync();
        var accessToken = await GetTokenWithCurlAsync(surl);
        var recorded = ReadFixtureRequest("oauth2-bearer-call", surl);

        var withIssuedToken = await ReplayAsync(surl, recorded.Replace("tok-0123456789_abc-DEF", accessToken));
        var withRecordedToken = await ReplayAsync(surl, recorded);

        StringAssert.StartsWith(withIssuedToken, "HTTP/1.1 200");
        StringAssert.EndsWith(withIssuedToken, Encoding.UTF8.GetString(ServedFile));
        StringAssert.StartsWith(withRecordedToken, "HTTP/1.1 401");
    }

    // The pinned Windows build checks revocation and the test authority publishes none, so each run adds
    // --ssl-no-revoke beside --cacert (ADR-0010); OpenSSL builds ignore it.
    private string CaFile => authority!.CaCertificateFile;

    private TestCertificateAuthority? authority;

    private async Task<SurlOnLoopback> StartAsync()
    {
        authority = TestCertificateAuthority.Create();
        disposables.Add(authority);

        return await SurlOnLoopback.StartAsync(
            "https",
            new Dictionary<string, byte[]> { ["hello.txt"] = ServedFile },
            [],
            [
                "--cert", authority.ServerCertificateFile, "--key", authority.ServerKeyFile,
                "--oauth2-client", "app:s3cret",
            ],
            TestContext.CancellationToken);
    }

    private async Task<string> GetTokenWithCurlAsync(SurlOnLoopback surl)
    {
        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--ssl-no-revoke", "--cacert", CaFile, "-u", "app:s3cret", "-d", "grant_type=client_credentials",
            surl.UrlOf("oauth2/token"));
        Assert.AreEqual(0, result.ExitCode, result.StandardError);

        using var token = JsonDocument.Parse(result.StandardOutput);
        return token.RootElement.GetProperty("access_token").GetString()!;
    }

    private static (string Body, string Status) SplitBodyAndStatus(byte[] output)
    {
        var text = Encoding.UTF8.GetString(output);
        var separator = text.LastIndexOf('\n');

        return (text[..separator], text[(separator + 1)..]);
    }

    private static string ReadFixtureRequest(string fixture, SurlOnLoopback surl)
    {
        using var stream = typeof(UpstreamCurlGetsAnOAuth2TokenFromSurlTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var recorded = reader.ReadToEnd();
        var recordedHost = recorded.Split("\r\n").Single(line => line.StartsWith("Host: ", StringComparison.Ordinal));

        return recorded.Replace(recordedHost, $"Host: 127.0.0.1:{surl.BaseUrl.Port}");
    }

    private async Task<string> ReplayAsync(SurlOnLoopback surl, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", surl.BaseUrl.Port, TestContext.CancellationToken);
        // The replay shows how surl reads the recorded bytes; the certificate is checked by the curl runs.
        await using var tls = new SslStream(client.GetStream(), false, (_, _, _, _) => true);
        await tls.AuthenticateAsClientAsync("127.0.0.1");
        await tls.WriteAsync(Encoding.Latin1.GetBytes(request), TestContext.CancellationToken);
        await tls.FlushAsync(TestContext.CancellationToken);

        return await ReadAnswerAsync(tls);
    }

    private async Task<string> ReadAnswerAsync(Stream stream)
    {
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

        return Encoding.UTF8.GetString([.. received]);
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
}
