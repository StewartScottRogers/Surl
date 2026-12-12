using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Surl.Api;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build against a live, in-process <see cref="SurlServer"/> on <c>https</c> started with
/// <c>--dpop-required</c> (ADR-0223, BL-2744). Upstream curl 8.21.0 has no DPoP option (<c>--help all</c> read 2026-12-11), so
/// the test computes each RFC 9449 proof itself, ES256 with a key generated here, <c>htm</c>, <c>htu</c> and <c>iat</c> from
/// the request and the clock, <c>jti</c> unique and <c>ath</c> the token's SHA-256, and curl sends it with
/// <c>-H "DPoP: ..."</c> and <c>-H "Authorization: DPoP t0ken"</c>. The answers are judged by RFC 9449 sections 4.3, 7.1 and
/// 11.1 and RFC 6750; the exact <c>WWW-Authenticate</c> bytes are Surl's own (ADR-0223 decision 4). The proofs are never a
/// client's output. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlSendsDpopProofsToSurlTests
{
    private const string Token = "t0ken";
    private const string Resource = "hello.txt";
    private const string InvalidTokenChallenge = "DPoP error=\"invalid_token\", algs=\"ES256 PS256 RS256\"";
    private const string InvalidProofChallenge = "DPoP error=\"invalid_dpop_proof\", algs=\"ES256 PS256 RS256\"";

    private readonly List<IDisposable> disposables = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DisposeResources()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    [TestMethod]
    public async Task ValidProof_ExitsZeroAndServesTheResource200()
    {
        await using var server = await StartAsync();

        var result = await GetAsync(server, ProofFor(server, "jti-valid"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, body) = SplitHeadersAndBody(result);
        Assert.AreEqual("200", StatusOf(headers));
        Assert.AreEqual("hello\n", body);
        Assert.IsEmpty(HeadersOf(headers, "WWW-Authenticate"));
    }

    [TestMethod]
    public async Task BearerToken_ExitsZeroAnd401WithTheInvalidTokenChallenge()
    {
        await using var server = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, [.. CurlBase, "-i", "--oauth2-bearer", Token, UrlOf(server)]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, _) = SplitHeadersAndBody(result);
        Assert.AreEqual("401", StatusOf(headers));
        CollectionAssert.Contains(HeadersOf(headers, "WWW-Authenticate"), InvalidTokenChallenge);
    }

    [TestMethod]
    public async Task BearerTokenWithTheFailOption_ExitsTwentyTwo()
    {
        await using var server = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, [.. CurlBase, "-f", "--oauth2-bearer", Token, UrlOf(server)]);

        Assert.AreEqual(22, result.ExitCode);
        StringAssert.Contains(result.StandardError, "401");
    }

    [TestMethod]
    public async Task NoCredentials_ExitsZeroAnd401WithTheBareDpopChallenge()
    {
        await using var server = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, [.. CurlBase, "-i", UrlOf(server)]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, _) = SplitHeadersAndBody(result);
        Assert.AreEqual("401", StatusOf(headers));
        CollectionAssert.Contains(HeadersOf(headers, "WWW-Authenticate"), "DPoP algs=\"ES256 PS256 RS256\"");
    }

    [TestMethod]
    public async Task ReplayedProof_ExitsZeroServesTheFirstAndRefusesTheSecondWithTheInvalidProofChallenge()
    {
        await using var server = await StartAsync();
        var proof = ProofFor(server, "jti-replayed");

        var first = await GetAsync(server, proof);
        var second = await GetAsync(server, proof);

        Assert.AreEqual(0, first.ExitCode, first.StandardError);
        Assert.AreEqual("200", StatusOf(SplitHeadersAndBody(first).Headers));
        Assert.AreEqual(0, second.ExitCode, second.StandardError);
        var (headers, _) = SplitHeadersAndBody(second);
        Assert.AreEqual("401", StatusOf(headers));
        CollectionAssert.Contains(HeadersOf(headers, "WWW-Authenticate"), InvalidProofChallenge);
    }

    [TestMethod]
    public async Task ProofForAnotherUri_ExitsZeroAnd401WithTheInvalidProofChallenge()
    {
        await using var server = await StartAsync();
        var proof = ProofFor(server, "jti-other-uri", uri: new Uri(server.BoundUrl, "other.txt").AbsoluteUri);

        var result = await GetAsync(server, proof);

        AssertRefusedAsAnInvalidProof(result);
    }

    [TestMethod]
    public async Task ProofForAnotherMethod_ExitsZeroAnd401WithTheInvalidProofChallenge()
    {
        await using var server = await StartAsync();
        var proof = ProofFor(server, "jti-other-method", method: "POST");

        var result = await GetAsync(server, proof);

        AssertRefusedAsAnInvalidProof(result);
    }

    [TestMethod]
    public async Task ProofForAnotherToken_ExitsZeroAnd401WithTheInvalidProofChallenge()
    {
        await using var server = await StartAsync();
        var proof = ProofFor(server, "jti-other-token", token: "other-token");

        var result = await GetAsync(server, proof);

        AssertRefusedAsAnInvalidProof(result);
    }

    [TestMethod]
    public async Task ProofOlderThanTheWindow_ExitsZeroAnd401WithTheInvalidProofChallenge()
    {
        await using var server = await StartAsync();
        var proof = ProofFor(server, "jti-old", issuedAt: DateTimeOffset.UtcNow.AddHours(-1));

        var result = await GetAsync(server, proof);

        AssertRefusedAsAnInvalidProof(result);
    }

    private static void AssertRefusedAsAnInvalidProof(UpstreamCurlRunResult result)
    {
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, _) = SplitHeadersAndBody(result);
        Assert.AreEqual("401", StatusOf(headers));
        CollectionAssert.Contains(HeadersOf(headers, "WWW-Authenticate"), InvalidProofChallenge);
    }

    // The pinned Windows build checks revocation and the test authority publishes none, so each run adds
    // --ssl-no-revoke beside --cacert (ADR-0010); OpenSSL builds ignore it. The pinned Linux and macOS builds
    // carry HTTP/2 and offer h2 in ALPN, so surl answers them in HTTP/2 while the Windows build speaks HTTP/1.1;
    // --http1.1 pins the exchange on every platform.
    private string[] CurlBase => ["-sS", "--http1.1", "--ssl-no-revoke", "--cacert", authority!.CaCertificateFile];

    private TestCertificateAuthority? authority;

    private ECDsa? proofKey;

    private async Task<SurlServer> StartAsync()
    {
        authority = TestCertificateAuthority.Create();
        disposables.Add(authority);
        proofKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        disposables.Add(proofKey);
        var options = new SurlServerOptions
        {
            RecordExchanges = true,
            CertificateFile = authority.ServerCertificateFile,
            KeyFile = authority.ServerKeyFile,
        };
        options.ListenUrls.Add("https://127.0.0.1:0");
        options.Files[Resource] = "hello\n"u8.ToArray();
        options.AdditionalArguments.Add("--dpop-required");
        options.AdditionalArguments.Add("--user");
        options.AdditionalArguments.Add(":" + Token);

        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private static string UrlOf(SurlServer server) => new Uri(server.BoundUrl, Resource).AbsoluteUri;

    private Task<UpstreamCurlRunResult> GetAsync(SurlServer server, string proof) =>
        PinnedUpstreamCurl.RunAsync(
            TestContext, [.. CurlBase, "-i", "-H", "DPoP: " + proof, "-H", "Authorization: DPoP " + Token, UrlOf(server)]);

    // RFC 9449 section 4.2: typ dpop+jwt, alg ES256, the public key as jwk; claims jti, htm, htu, iat and, for a resource, ath.
    private string ProofFor(
        SurlServer server, string jti, string method = "GET", string? uri = null, string token = Token, DateTimeOffset? issuedAt = null)
    {
        var header = $$"""{"typ":"dpop+jwt","alg":"ES256","jwk":{{PublicJwk(proofKey!)}}}""";
        var ath = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
        var iat = (issuedAt ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
        var claims = $$"""{"jti":"{{jti}}","htm":"{{method}}","htu":"{{uri ?? UrlOf(server)}}","iat":{{iat}},"ath":"{{ath}}"}""";
        var signingInput = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(header)) + "." + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(claims));
        var signature = proofKey!.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return signingInput + "." + Base64Url.EncodeToString(signature);
    }

    private static string PublicJwk(ECDsa key)
    {
        var point = key.ExportParameters(includePrivateParameters: false).Q;

        return $$"""{"kty":"EC","crv":"P-256","x":"{{Base64Url.EncodeToString(point.X!)}}","y":"{{Base64Url.EncodeToString(point.Y!)}}"}""";
    }

    private static (string Headers, string Body) SplitHeadersAndBody(UpstreamCurlRunResult result)
    {
        var text = Encoding.UTF8.GetString(result.StandardOutput);
        var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);

        return (text[..separator], text[(separator + 4)..]);
    }

    private static string StatusOf(string headers) => headers.Split("\r\n")[0].Split(' ')[1];

    // A 401 lists every scheme still offered (ADR-0223 decision 2), so the DPoP challenge is one of several fields.
    private static List<string> HeadersOf(string headers, string name) =>
        [.. headers.Split("\r\n").Where(line => line.StartsWith(name + ": ", StringComparison.OrdinalIgnoreCase))
            .Select(line => line[(name.Length + 2)..])];
}
