using System.Text;
using Surl.Api;
using Surl.PrivacyPass;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build runs the whole token type 1 (private verification, RFC 9578 section 5) Privacy Pass exchange against a
/// live, in-process <see cref="SurlServer"/> that is issuer and origin (<c>--privacy-pass-issuer --privacy-pass-type 1
/// --privacy-pass-seed 7 --require-private-token /secret</c>; ADR-0224, BL-2812): the <c>401</c> challenge of type 1, the issuer
/// directory, a 52-byte <c>TokenRequest</c> posted with <c>--data-binary</c> answered by a 145-byte <c>TokenResponse</c>, and the redemption of
/// the 146-byte token with <c>-H "Authorization: PrivateToken token=..."</c>, a second redemption being refused. Upstream curl 8.21.0 has no
/// Privacy Pass option, so the client's VOPRF work is <see cref="PrivacyPassTokenRequester"/>'s and curl carries the bytes. The requests are
/// the ones <see cref="UpstreamCurlRedeemsAPrivateTokenAtSurlTests"/> pins, except the token request, recorded with
/// <c>Record-CurlExchange.ps1</c> on 2026-12-12 as <c>privacy-pass-token-request-type1</c> (Fixtures/README.md). Inconclusive where no pinned
/// build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlRedeemsAType1TokenAtSurlTests
{
    private const string SecretPath = "/secret";
    private static readonly byte[] BlankLine = "\r\n\r\n"u8.ToArray();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ChallengeGet_ExitsZeroWith401AndATypeOneChallengeForTheVoprfKey()
    {
        await using var server = await StartAsync();

        var result = await GetAsync(server, SecretPath);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, _) = Split(result);
        StringAssert.StartsWith(headers, "HTTP/1.1 401");
        var challenge = ReadChallenge(headers);
        Assert.IsTrue(TokenChallenge.TryParse(challenge.ChallengeBytes, out var parsed));
        Assert.AreEqual(1, parsed!.TokenType);
        Assert.IsTrue(VoprfTokenKey.TryDecode(challenge.TokenKey!, out _));
    }

    [TestMethod]
    public async Task DirectoryGet_ExitsZeroWithTheDirectoryHoldingTheChallengesTypeOneKey()
    {
        await using var server = await StartAsync();
        var challenge = ReadChallenge(Split(await GetAsync(server, SecretPath)).Headers);

        var result = await GetAsync(server, IssuerDirectory.WellKnownPath);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.IsTrue(IssuerDirectory.TryRead(Split(result).Body, out var directory));
        Assert.AreEqual(1, directory!.TokenKeys[0].TokenType);
        CollectionAssert.AreEqual(challenge.TokenKey, directory.TokenKeys[0].TokenKey);
    }

    [TestMethod]
    public async Task TokenRequestPost_ExitsZeroWithAnEvaluationAndProofThatFinalizeToAToken()
    {
        await using var server = await StartAsync();
        var (pending, requester) = await BeginAsync(server);

        var result = await PostTokenRequestAsync(server, pending.Request.Encode());

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, body) = Split(result);
        StringAssert.StartsWith(headers, "HTTP/1.1 200");
        StringAssert.Contains(headers.ToLowerInvariant(), "content-type: application/private-token-response");
        Assert.HasCount(VoprfTokenFormat.TokenResponseLength, body);
        Assert.IsTrue(requester.TryFinishVoprfIssuance(pending, body, out var token), "the TokenResponse and its proof finalize to a token");
        Assert.HasCount(VoprfTokenFormat.TokenLength, token!.Encode());
        AssertCurlSentTheRecordedHead(server);
    }

    [TestMethod]
    public async Task TokenRequestPostOfTheWrongLength_ExitsZeroWith422()
    {
        await using var server = await StartAsync();

        var result = await PostTokenRequestAsync(server, new byte[10]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        StringAssert.StartsWith(Split(result).Headers, "HTTP/1.1 422");
    }

    [TestMethod]
    public async Task Redemption_IsServed200ThenTheSameTokenIsRefused401WithAFreshChallenge()
    {
        await using var server = await StartAsync();
        var authorization = PrivateTokenHeaders.FormatAuthorization(await IssueTokenAsync(server));

        var first = await RedeemAsync(server, authorization);
        var second = await RedeemAsync(server, authorization);

        Assert.AreEqual(0, first.ExitCode, first.StandardError);
        var (firstHeaders, firstBody) = Split(first);
        StringAssert.StartsWith(firstHeaders, "HTTP/1.1 200");
        Assert.AreEqual("the guarded page", Encoding.UTF8.GetString(firstBody));
        Assert.AreEqual(0, second.ExitCode, second.StandardError);
        var (secondHeaders, _) = Split(second);
        StringAssert.StartsWith(secondHeaders, "HTTP/1.1 401");
        Assert.IsTrue(TokenChallenge.TryParse(ReadChallenge(secondHeaders).ChallengeBytes, out _));
    }

    private async Task<SurlServer> StartAsync()
    {
        var options = new SurlServerOptions { RecordExchanges = true, AllowAnonymous = true };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.Files["secret"] = "the guarded page"u8.ToArray();
        options.PrivacyPassIssuer = true;
        options.PrivacyPassTypes.Add(1);
        options.PrivacyPassSeed = 7;
        options.RequirePrivateTokenPaths.Add(SecretPath);

        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private Task<UpstreamCurlRunResult> GetAsync(SurlServer server, string path) =>
        PinnedUpstreamCurl.RunAsync(TestContext, ["-sS", "--http1.1", "-i", new Uri(server.BoundUrl, path).AbsoluteUri]);

    private async Task<UpstreamCurlRunResult> PostTokenRequestAsync(SurlServer server, byte[] body)
    {
        var file = Path.Combine(Path.GetTempPath(), $"surl-token-request-type1-{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(file, body, TestContext.CancellationToken);
        try
        {
            return await PinnedUpstreamCurl.RunAsync(
                TestContext,
                [
                    "-sS", "--http1.1", "-i",
                    "-H", "Content-Type: application/private-token-request", "--data-binary", "@" + file,
                    new Uri(server.BoundUrl, "/privacy-pass/token-request").AbsoluteUri,
                ]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private Task<UpstreamCurlRunResult> RedeemAsync(SurlServer server, string authorization) =>
        PinnedUpstreamCurl.RunAsync(
            TestContext,
            ["-sS", "--http1.1", "-i", "-H", "Authorization: " + authorization, new Uri(server.BoundUrl, SecretPath).AbsoluteUri]);

    // The challenge and the token key come from curl's own 401, the way a client reads them.
    private async Task<(PendingVoprfIssuance Pending, PrivacyPassTokenRequester Requester)> BeginAsync(SurlServer server)
    {
        var challenge = ReadChallenge(Split(await GetAsync(server, SecretPath)).Headers);
        Assert.IsTrue(TokenChallenge.TryParse(challenge.ChallengeBytes, out var parsed));
        Assert.IsTrue(VoprfTokenKey.TryDecode(challenge.TokenKey!, out var key));
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "test"));

        return (requester.BeginVoprfIssuance(parsed!, key!), requester);
    }

    private async Task<VoprfToken> IssueTokenAsync(SurlServer server)
    {
        var (pending, requester) = await BeginAsync(server);
        var response = await PostTokenRequestAsync(server, pending.Request.Encode());
        Assert.AreEqual(0, response.ExitCode, response.StandardError);
        Assert.IsTrue(requester.TryFinishVoprfIssuance(pending, Split(response).Body, out var token));

        return token!;
    }

    private static PrivateTokenChallengeParameters ReadChallenge(string headers)
    {
        var field = headers.Split("\r\n").Single(line => line.StartsWith("WWW-Authenticate: ", StringComparison.OrdinalIgnoreCase))["WWW-Authenticate: ".Length..];

        return PrivateTokenHeaders.ReadChallenges(field).Single();
    }

    private static (string Headers, byte[] Body) Split(UpstreamCurlRunResult result)
    {
        var bytes = result.StandardOutput;
        var separator = bytes.AsSpan().IndexOf(BlankLine);

        return (Encoding.Latin1.GetString(bytes, 0, separator), bytes[(separator + BlankLine.Length)..]);
    }

    // What curl sent must start with the recorded head, with the recorder's host replaced.
    private static void AssertCurlSentTheRecordedHead(SurlServer server)
    {
        using var stream = typeof(UpstreamCurlRedeemsAType1TokenAtSurlTests).Assembly.GetManifestResourceStream("Fixtures/privacy-pass-token-request-type1/request.bin")
            ?? throw new InvalidOperationException("Fixture privacy-pass-token-request-type1 is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var recorded = reader.ReadToEnd();
        var head = recorded[..(recorded.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)];
        var recordedHost = head.Split("\r\n").Single(line => line.StartsWith("Host: ", StringComparison.Ordinal));
        var expected = head.Replace(recordedHost, $"Host: 127.0.0.1:{server.BoundUrl.Port}");

        var received = server.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received)).ToList();
        Assert.IsTrue(
            received.Any(request => request.StartsWith(expected, StringComparison.Ordinal)),
            "curl's token request differs from the recorded one.");
    }
}
