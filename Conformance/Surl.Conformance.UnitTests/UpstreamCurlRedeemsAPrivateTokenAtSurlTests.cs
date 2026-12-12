using System.Text;
using Surl.Api;
using Surl.PrivacyPass;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build runs the whole Privacy Pass exchange (RFC 9577, RFC 9578; ADR-0224, BL-2753) against a live,
/// in-process <see cref="SurlServer"/> that is both issuer and origin (<c>--privacy-pass-issuer</c>, <c>--privacy-pass-seed</c>,
/// <c>--require-private-token /secret</c>, with anonymous access allowed because the issuer path asks the instance's login, ADR-0224 decision 3): the <c>401</c> challenge, the issuer directory, a <c>TokenRequest</c> posted with
/// <c>--data-binary</c>, and the redemption with <c>-H "Authorization: PrivateToken token=..."</c>, a second redemption of the same
/// token being refused. Upstream curl 8.21.0 has no Privacy Pass option and so cannot make a token: the test does the client's
/// cryptography with <see cref="PrivacyPassTokenRequester"/> and curl carries the bytes, so every request is a generic curl one. The
/// answers are judged by RFC 9577 and RFC 9578. The requests curl sends were recorded with <c>Record-CurlExchange.ps1</c> on
/// 2026-12-12 (Fixtures/README.md); each case checks curl sent those bytes again, with the host, the token and the body's bytes
/// (the request's head only) set aside. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlRedeemsAPrivateTokenAtSurlTests
{
    private const string SecretPath = "/secret";
    private static readonly byte[] BlankLine = "\r\n\r\n"u8.ToArray();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ChallengeGet_ExitsZeroWith401AndAPrivateTokenChallengeForTheTokenKey()
    {
        await using var server = await StartAsync();

        var result = await GetAsync(server, SecretPath);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, _) = Split(result);
        StringAssert.StartsWith(headers, "HTTP/1.1 401");
        var challenge = ReadChallenge(headers);
        Assert.IsTrue(TokenChallenge.TryParse(challenge.ChallengeBytes, out var parsed));
        Assert.AreEqual(2, parsed!.TokenType);
        Assert.AreEqual(32, parsed.RedemptionContext.Length);
        Assert.AreEqual($"127.0.0.1:{server.BoundUrl.Port}", parsed.OriginInfo);
        Assert.IsNotNull(challenge.TokenKey);
        AssertCurlSentTheRecordedHead(server, "privacy-pass-challenge-get", withBody: false);
    }

    [TestMethod]
    public async Task DirectoryGet_ExitsZeroWithTheRfc9578DirectoryHoldingTheChallengesTokenKey()
    {
        await using var server = await StartAsync();
        var challenge = ReadChallenge(Split(await GetAsync(server, SecretPath)).Headers);

        var result = await GetAsync(server, IssuerDirectory.WellKnownPath);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, body) = Split(result);
        StringAssert.StartsWith(headers, "HTTP/1.1 200");
        StringAssert.Contains(headers.ToLowerInvariant(), "content-type: application/private-token-issuer-directory");
        Assert.IsTrue(IssuerDirectory.TryRead(body, out var directory));
        Assert.AreEqual(new Uri(server.BoundUrl, "/privacy-pass/token-request").AbsoluteUri, new Uri(server.BoundUrl, directory!.IssuerRequestUri).AbsoluteUri);
        Assert.AreEqual(2, directory.TokenKeys[0].TokenType);
        CollectionAssert.AreEqual(challenge.TokenKey, directory.TokenKeys[0].TokenKey);
        AssertCurlSentTheRecordedHead(server, "privacy-pass-directory-get", withBody: false);
    }

    [TestMethod]
    public async Task TokenRequestPost_ExitsZeroWithATokenResponseThatFinalizesToAValidToken()
    {
        await using var server = await StartAsync();
        var (pending, requester, _) = await BeginAsync(server);

        var result = await PostTokenRequestAsync(server, pending.Request.Encode());

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (headers, body) = Split(result);
        StringAssert.StartsWith(headers, "HTTP/1.1 200");
        StringAssert.Contains(headers.ToLowerInvariant(), "content-type: application/private-token-response");
        Assert.HasCount(256, body);
        Assert.IsTrue(requester.TryFinishIssuance(pending, body, out var token), "the TokenResponse finalizes to a token");
        Assert.IsNotNull(token);
        AssertCurlSentTheRecordedHead(server, "privacy-pass-token-request", withBody: true);
    }

    [TestMethod]
    public async Task TokenRequestPostOfTheWrongLength_ExitsZeroWith422AndWithFailOnErrorExits22()
    {
        await using var server = await StartAsync();

        var plain = await PostTokenRequestAsync(server, new byte[10]);
        var failing = await PostTokenRequestAsync(server, new byte[10], "-f");

        Assert.AreEqual(0, plain.ExitCode, plain.StandardError);
        StringAssert.StartsWith(Split(plain).Headers, "HTTP/1.1 422");
        Assert.AreEqual(22, failing.ExitCode, failing.StandardError);
    }

    [TestMethod]
    public async Task Redemption_IsServed200ThenTheSameTokenIsRefused401WithAFreshChallenge()
    {
        await using var server = await StartAsync();
        var token = await IssueTokenAsync(server);
        var authorization = PrivateTokenHeaders.FormatAuthorization(token);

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
        AssertCurlSentTheRecordedHead(server, "privacy-pass-redeem", withBody: false, ("PrivateToken token=TOKENVALUE", authorization));
    }

    [TestMethod]
    public async Task RedemptionWithAFailOnErrorFlag_ExitsZeroOnceAndTwentyTwoOnTheReplay()
    {
        await using var server = await StartAsync();
        var authorization = PrivateTokenHeaders.FormatAuthorization(await IssueTokenAsync(server));

        var first = await RedeemAsync(server, authorization, "-f");
        var second = await RedeemAsync(server, authorization, "-f");

        Assert.AreEqual(0, first.ExitCode, first.StandardError);
        Assert.AreEqual(22, second.ExitCode, second.StandardError);
    }

    [TestMethod]
    public async Task RedemptionWithATokenForAnotherPath_IsRefused401()
    {
        await using var server = await StartAsync(["--require-private-token", "/other"]);
        var token = await IssueTokenAsync(server);

        var result = await RedeemAsync(server, PrivateTokenHeaders.FormatAuthorization(token), path: "/other");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        StringAssert.StartsWith(Split(result).Headers, "HTTP/1.1 401");
    }

    private async Task<SurlServer> StartAsync(string[]? more = null)
    {
        var options = new SurlServerOptions { RecordExchanges = true, AllowAnonymous = true };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.Files["secret"] = "the guarded page"u8.ToArray();
        options.Files["other"] = "another guarded page"u8.ToArray();
        foreach (var argument in (string[])["--privacy-pass-issuer", "--privacy-pass-seed", "7", "--require-private-token", SecretPath, .. more ?? []])
        {
            options.AdditionalArguments.Add(argument);
        }

        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private Task<UpstreamCurlRunResult> GetAsync(SurlServer server, string path) =>
        PinnedUpstreamCurl.RunAsync(TestContext, ["-sS", "--http1.1", "-i", new Uri(server.BoundUrl, path).AbsoluteUri]);

    private async Task<UpstreamCurlRunResult> PostTokenRequestAsync(SurlServer server, byte[] body, params string[] more)
    {
        var file = Path.Combine(Path.GetTempPath(), $"surl-token-request-{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(file, body, TestContext.CancellationToken);
        try
        {
            return await PinnedUpstreamCurl.RunAsync(
                TestContext,
                [
                    "-sS", "--http1.1", "-i", .. more,
                    "-H", "Content-Type: application/private-token-request", "--data-binary", "@" + file,
                    new Uri(server.BoundUrl, "/privacy-pass/token-request").AbsoluteUri,
                ]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private Task<UpstreamCurlRunResult> RedeemAsync(SurlServer server, string authorization, string? more = null, string path = SecretPath) =>
        PinnedUpstreamCurl.RunAsync(
            TestContext,
            ["-sS", "--http1.1", "-i", .. (more is null ? (string[])[] : [more]), "-H", "Authorization: " + authorization, new Uri(server.BoundUrl, path).AbsoluteUri]);

    // The challenge and the token key come from curl's own 401, the way a client reads them.
    private async Task<(PendingIssuance Pending, PrivacyPassTokenRequester Requester, PrivateTokenChallengeParameters Challenge)> BeginAsync(
        SurlServer server, string path = SecretPath)
    {
        var challenge = ReadChallenge(Split(await GetAsync(server, path)).Headers);
        Assert.IsTrue(TokenChallenge.TryParse(challenge.ChallengeBytes, out var parsed));
        Assert.IsTrue(TokenKey.TryDecode(challenge.TokenKey!, out var key));
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "test"));

        return (requester.BeginIssuance(parsed!, key!), requester, challenge);
    }

    private async Task<Token> IssueTokenAsync(SurlServer server, string path = SecretPath)
    {
        var (pending, requester, _) = await BeginAsync(server, path);
        var response = await PostTokenRequestAsync(server, pending.Request.Encode());
        Assert.AreEqual(0, response.ExitCode, response.StandardError);
        Assert.IsTrue(requester.TryFinishIssuance(pending, Split(response).Body, out var token));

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

    // What curl sent must be the head of the recorded request, with the recorder's host and the issued token replaced.
    private static void AssertCurlSentTheRecordedHead(SurlServer server, string fixture, bool withBody, (string Recorded, string Issued)? replacement = null)
    {
        using var stream = typeof(UpstreamCurlRedeemsAPrivateTokenAtSurlTests).Assembly.GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var recorded = reader.ReadToEnd();
        var expected = withBody ? recorded[..(recorded.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)] : recorded;
        var recordedHost = expected.Split("\r\n").Single(line => line.StartsWith("Host: ", StringComparison.Ordinal));
        expected = expected.Replace(recordedHost, $"Host: 127.0.0.1:{server.BoundUrl.Port}");
        if (replacement is { } swap)
        {
            expected = expected.Replace(swap.Recorded, swap.Issued);
        }

        var received = server.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received)).ToList();
        Assert.IsTrue(
            received.Any(request => withBody ? request.StartsWith(expected, StringComparison.Ordinal) : request == expected),
            $"curl's request for {fixture} differs from the recorded one.");
    }
}
