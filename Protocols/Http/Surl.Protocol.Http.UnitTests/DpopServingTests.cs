using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.Dpop;
using Surl.Jose;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// The HTTP server with a <see cref="DpopRequirement"/> (ADR-0223 decisions 4 and 6): a token is taken only as
/// <c>Authorization: DPoP</c> with a valid proof, and every refusal is a <c>401</c> whose <c>WWW-Authenticate</c> is checked byte
/// for byte against RFC 9449 section 7.1's figures 15 and 16 and section 9's figure 24. Proofs are signed here with the BCL's
/// <see cref="ECDsa"/>, never by a client.
/// </summary>
[TestClass]
public sealed class DpopServingTests
{
    private const string Token = "t0ken";
    private const string Url = "http://127.0.0.1:18050/file.txt";
    private const string BearerChallenge = "Bearer realm=\"surl\"";
    private const string DefaultAlgs = "ES256 PS256 RS256";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private int _jti;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_DpopTokenWithAValidProof_ServesTheFile()
    {
        var requirement = Requirement(out _);

        var (written, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), requirement);

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
        StringAssert.EndsWith(written, FileBody);
    }

    [TestMethod]
    public async Task ServeAsync_DpopSchemeInAnyCase_IsTakenAsDpop()
    {
        var requirement = Requirement(out _);

        var (written, _) = await ServeHttp1Async(Get("dpop " + Token, Proof()), requirement);

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ServeAsync_BearerToken_IsRefusedInvalidTokenByteForByte()
    {
        var requirement = Requirement(out _);

        var (written, _) = await ServeHttp1Async(Get("Bearer " + Token), requirement);

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "\r\nWWW-Authenticate: DPoP error=\"invalid_token\", algs=\"" + DefaultAlgs + "\"\r\n");
        Assert.DoesNotContain("Bearer realm", written, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_NoAuthorization_IsChallengedWithTheDpopSchemeAndNoError()
    {
        var requirement = Requirement(out _);

        var (written, _) = await ServeHttp1Async(Get(null), requirement);

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "\r\nWWW-Authenticate: DPoP algs=\"" + DefaultAlgs + "\"\r\n");
        Assert.DoesNotContain("Bearer", written, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_NoAuthorizationWithEs256AndPs256_IsRfc9449Figure15()
    {
        var requirement = Requirement(out _, new DpopProofPolicy([JwsAlgorithm.Es256, JwsAlgorithm.Ps256]));

        var (written, _) = await ServeHttp1Async(Get(null), requirement);

        // RFC 9449 section 7.1, figure 15: WWW-Authenticate: DPoP algs="ES256 PS256"
        StringAssert.Contains(written, "\r\nWWW-Authenticate: DPoP algs=\"ES256 PS256\"\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_UnknownTokenWithOneAlgorithm_IsRfc9449Figure16WithoutADescription()
    {
        var requirement = Requirement(out _, new DpopProofPolicy([JwsAlgorithm.Es256]));

        var (written, _) = await ServeHttp1Async(Get("DPoP other", Proof(token: "other")), requirement);

        // RFC 9449 section 7.1, figure 16: DPoP error="invalid_token", error_description="...", algs="ES256" (the description is optional)
        StringAssert.Contains(written, "\r\nWWW-Authenticate: DPoP error=\"invalid_token\", algs=\"ES256\"\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_DpopTokenWithNoProof_IsInvalidDpopProof()
    {
        var requirement = Requirement(out _);

        var (written, _) = await ServeHttp1Async(Get("DPoP " + Token), requirement);

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "\r\nWWW-Authenticate: DPoP error=\"invalid_dpop_proof\", algs=\"" + DefaultAlgs + "\"\r\n");
        Assert.DoesNotContain("DPoP-Nonce", written, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_DpopSchemeWithNoToken_IsInvalidDpopProof()
    {
        var requirement = Requirement(out _);

        var (written, _) = await ServeHttp1Async(Get("DPoP"), requirement);

        StringAssert.Contains(written, "error=\"invalid_dpop_proof\"");
    }

    [TestMethod]
    public async Task ServeAsync_ProofForAnotherUrl_IsInvalidDpopProof()
    {
        var requirement = Requirement(out _);

        var (written, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof(htu: "http://127.0.0.1:18050/other.txt")), requirement);

        StringAssert.Contains(written, "error=\"invalid_dpop_proof\"");
    }

    [TestMethod]
    public async Task ServeAsync_ProofReplayed_IsInvalidDpopProof()
    {
        var requirement = Requirement(out _);
        var proof = Proof();

        var (first, _) = await ServeHttp1Async(Get("DPoP " + Token, proof), requirement);
        var (second, _) = await ServeHttp1Async(Get("DPoP " + Token, proof), requirement);

        StringAssert.StartsWith(first, "HTTP/1.1 200 ");
        StringAssert.StartsWith(second, "HTTP/1.1 401 ");
        StringAssert.Contains(second, "error=\"invalid_dpop_proof\"");
    }

    [TestMethod]
    public async Task ServeAsync_ValidProofForATokenTheInnerSessionRefuses_IsInvalidToken()
    {
        var requirement = Requirement(out _);

        var (written, _) = await ServeHttp1Async(Get("DPoP wrong", Proof(token: "wrong")), requirement);

        StringAssert.Contains(written, "\r\nWWW-Authenticate: DPoP error=\"invalid_token\", algs=\"" + DefaultAlgs + "\"\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_ProofByTheBoundKey_IsServed()
    {
        var requirement = Requirement(out _, bound: [Thumbprint()]);

        var (written, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), requirement);

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ServeAsync_ProofByAnotherKeyThanTheBoundOne_IsInvalidToken()
    {
        var requirement = Requirement(out _, bound: ["x".PadRight(43, 'A')]);

        var (written, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), requirement);

        StringAssert.Contains(written, "error=\"invalid_token\"");
    }

    [TestMethod]
    public async Task ServeAsync_AProviderTokenBoundToTheProofsKey_IsServedWhateverDpopBindNames()
    {
        var requirement = Requirement(out var clock, bound: ["x".PadRight(43, 'A')]);
        var provider = ProviderWithToken("bound-token", Thumbprint(), clock);

        var (written, _) = await ServeHttp1Async(Get("DPoP bound-token", Proof(token: "bound-token")), requirement, clock, provider: provider);

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ServeAsync_AProviderTokenBoundToAnotherKeyThanTheProofs_IsInvalidTokenAndPublishesTokenKeyMismatch()
    {
        var requirement = Requirement(out var clock);
        var provider = ProviderWithToken("bound-token", "x".PadRight(43, 'A'), clock);

        var (written, events) = await ServeHttp1Async(Get("DPoP bound-token", Proof(token: "bound-token")), requirement, clock, provider: provider);

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "error=\"invalid_token\"");
        Assert.AreEqual("token-key-mismatch", events.Events.OfType<DpopEvent>().Single(item => item.Action == DpopEvent.TokenRefused).Reason);
    }

    [TestMethod]
    public async Task ServeAsync_AProviderTokenWithNoKey_IsServedWithAProofOfAnyKey()
    {
        var requirement = Requirement(out var clock);
        var provider = ProviderWithToken("plain-token", null, clock);

        var (written, _) = await ServeHttp1Async(Get("DPoP plain-token", Proof(token: "plain-token")), requirement, clock, provider: provider);

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ServeAsync_ATokenEndpointRequestWithAProof_IssuesATokenTheFileIsThenServedForOnlyWithThatKeysProof()
    {
        var requirement = Requirement(out var clock);
        var provider = ProviderOverTokenEndpoint(requirement, clock);

        var (issued, _) = await ServeHttp1Async(TokenRequest(TokenProof("tj1")), requirement, clock, provider: provider);
        var token = Regex(issued, "\"access_token\":\"([^\"]+)\"");
        var (served, _) = await ServeHttp1Async(Get("DPoP " + token, Proof(token: token)), requirement, clock, provider: provider);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var (refused, _) = await ServeHttp1Async(Get("DPoP " + token, ProofBy(other, token)), requirement, clock, provider: provider);

        StringAssert.StartsWith(issued, "HTTP/1.1 200 ");
        StringAssert.Contains(issued, "\"token_type\":\"DPoP\"");
        StringAssert.StartsWith(served, "HTTP/1.1 200 ");
        StringAssert.Contains(refused, "error=\"invalid_token\"");
    }

    [TestMethod]
    public async Task ServeAsync_ATokenEndpointRequestWithNoncesOnAndNoNonce_IsAskedForTheAuthorizationServersNonce()
    {
        var requirement = Requirement(out var clock, nonces: true);
        var provider = ProviderOverTokenEndpoint(requirement, clock);

        var (refused, _) = await ServeHttp1Async(TokenRequest(TokenProof("tj1")), requirement, clock, provider: provider);

        StringAssert.StartsWith(refused, "HTTP/1.1 400 ");
        StringAssert.Contains(refused, "\"error\":\"use_dpop_nonce\"");
        Assert.AreEqual(requirement.Nonces!.Current(DpopNonceLabel.AuthorizationServer), Regex(refused, "DPoP-Nonce: ([^\r]+)\r\n"));
    }

    [TestMethod]
    public async Task ServeAsync_NoncesOn_FirstRequestIsAskedForANonceAndTheRetryIsServed()
    {
        var requirement = Requirement(out var clock, nonces: true);

        var (first, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), requirement, clock);
        var nonce = Regex(first, "DPoP-Nonce: ([^\r]+)\r\n");
        var (retry, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof(nonce: nonce)), requirement, clock);

        // RFC 9449 section 9, figure 24: 401, WWW-Authenticate: DPoP error="use_dpop_nonce" and a DPoP-Nonce field.
        StringAssert.StartsWith(first, "HTTP/1.1 401 ");
        StringAssert.Contains(first, "\r\nWWW-Authenticate: DPoP error=\"use_dpop_nonce\", algs=\"" + DefaultAlgs + "\"\r\n");
        StringAssert.Contains(first, "\r\nCache-Control: no-store\r\n");
        Assert.AreEqual(22, nonce.Length);
        StringAssert.StartsWith(retry, "HTTP/1.1 200 ");
        Assert.DoesNotContain("DPoP-Nonce", retry, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_NonceAfterItsLifetime_IsAskedForAFreshOne()
    {
        var requirement = Requirement(out var clock, nonces: true);
        var (first, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), requirement, clock);
        var stale = Regex(first, "DPoP-Nonce: ([^\r]+)\r\n");
        clock.Advance(TimeSpan.FromSeconds(301));

        var (second, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof(nonce: stale)), requirement, clock);

        StringAssert.Contains(second, "error=\"use_dpop_nonce\"");
        Assert.AreNotEqual(stale, Regex(second, "DPoP-Nonce: ([^\r]+)\r\n"));
    }

    [TestMethod]
    public async Task ServeAsync_SeededNonces_AreTheSameForTwoInstances()
    {
        var firstClock = new ManualTimeProvider(Now);
        var secondClock = new ManualTimeProvider(Now);
        var one = new DpopRequirement(firstClock, new DpopProofPolicy(), new DpopReplaySet(), new DpopNonceSource(new SeededDpopRandom(7), firstClock));
        var two = new DpopRequirement(secondClock, new DpopProofPolicy(), new DpopReplaySet(), new DpopNonceSource(new SeededDpopRandom(7), secondClock));

        var (a, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), one, firstClock);
        var (b, _) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), two, secondClock);

        Assert.AreEqual(Regex(a, "DPoP-Nonce: ([^\r]+)\r\n"), Regex(b, "DPoP-Nonce: ([^\r]+)\r\n"));
    }

    [TestMethod]
    public async Task ServeAsync_OtherScheme_IsJudgedByTheInnerSessionAndItsBearerChallengeIsReplaced()
    {
        var requirement = Requirement(out _);
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: Basic eDp5\r\n\r\n");

        var (written, _) = await ServeHttp1Async(request, requirement, challenges: ["Basic realm=\"surl\"", BearerChallenge]);

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "\r\nWWW-Authenticate: DPoP algs=\"" + DefaultAlgs + "\"\r\nWWW-Authenticate: Basic realm=\"surl\"\r\n");
        Assert.DoesNotContain("Bearer", written, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_NoLoginNeeded_IsServedAsBefore()
    {
        var server = new HttpProtocolServer(Store(), new AnonymousAuthenticationPolicy(), false, []) { Dpop = Requirement(out _) };

        var (written, _) = await ServeAsync(server, Get(null));

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ServeAsync_WithoutTheOptIn_BearerWorksAsBefore()
    {
        var server = new HttpProtocolServer(Store(), Policy(), false, []);

        var (written, _) = await ServeAsync(server, Get("Bearer " + Token));

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task CreateChallenges_ReplacesEveryBearerChallengeWithTheDpopOne()
    {
        var requirement = Requirement(out _);
        var inner = new Challenging(["Basic realm=\"surl\"", "Bearer", BearerChallenge, "Bearer,x", "Bearerish"]);
        var session = new DpopAuthenticationSession(inner, requirement, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var challenges = session.CreateChallenges();
        await Task.CompletedTask;

        CollectionAssert.AreEqual(new[] { "DPoP algs=\"" + DefaultAlgs + "\"", "Basic realm=\"surl\"", "Bearerish" }, challenges.ToArray());
    }

    [TestMethod]
    public async Task JudgeAsync_RequestWithNoHostField_IsInvalidDpopProof()
    {
        var session = new DpopAuthenticationSession(new Challenging([BearerChallenge]), Requirement(out _), Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));
        var request = new HttpAuthenticationRequest("GET", "/file.txt", false, [new("Authorization", "DPoP " + Token), new("DPoP", Proof())]);

        var verdict = await session.JudgeAsync(request, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "DPoP error=\"invalid_dpop_proof\", algs=\"" + DefaultAlgs + "\"" }, verdict.WwwAuthenticateValues.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_Http2DpopToken_IsServedAndABearerTokenIsRefused()
    {
        var requirement = Requirement(out _);
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(
            Http2TestClient.Start(),
            client.Get(1, "/file.txt", true, ("authorization", "DPoP " + Token), ("dpop", Proof())),
            client.Get(3, "/file.txt", true, ("authorization", "Bearer " + Token)));
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));

        await new HttpProtocolServer(Store(), Policy(), false, []) { Dpop = requirement }.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var responses = Http2TestClient.Responses(connection.WrittenBytes);
        Assert.AreEqual("200", responses[1].Status);
        Assert.AreEqual("401", responses[3].Status);
    }

    [TestMethod]
    public async Task ServeAsync_Http3DpopToken_IsServedAndAProofReplayIsRefused()
    {
        var requirement = Requirement(out _);
        using var client = new Http3TestClient { ProtocolServerPolicy = Policy(), Dpop = requirement };
        await client.StartAsync(TestContext.CancellationToken);
        var proof = Proof();

        client.Send(0, client.Request("GET", "/file.txt", ("authorization", "DPoP " + Token), ("dpop", proof)), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);
        client.Send(4, client.Request("GET", "/file.txt", ("authorization", "DPoP " + Token), ("dpop", proof)), fin: true);
        await client.UntilAsync(() => client.HasEnded(4), TestContext.CancellationToken);

        Assert.AreEqual("200", client.Response(0).Status);
        Assert.AreEqual("401", client.Response(4).Status);
    }

    [TestMethod]
    public void CreateRedactor_WithDpop_WithholdsTheProofFieldInHttp1AndHttp3()
    {
        var proof = Proof();
        var http1 = (HttpProtocolServer: new HttpProtocolServer(Store(), Policy(), false, []) { Dpop = Requirement(out _) }, Output: new ArrayBufferWriter<byte>());
        var redactor = http1.HttpProtocolServer.CreateRedactor(new ExchangeRedactionContext(1, "http"));

        redactor.Redact(Get("DPoP " + Token, proof), http1.Output);
        redactor.Flush(http1.Output);
        var h3 = new Http3ProtocolServer(Store(), Policy(), [], _key, TimeSpan.Zero) { Dpop = Requirement(out _) }.CreateRedactor(new ExchangeRedactionContext(1, "https"));

        var logged = Encoding.Latin1.GetString(http1.Output.WrittenSpan);
        Assert.DoesNotContain(proof, logged, StringComparison.Ordinal);
        StringAssert.Contains(logged, "DPoP: ****");
        Assert.IsNotNull(h3);
    }

    [TestMethod]
    public async Task ServeAsync_ValidProof_PublishesProofAcceptedAndOneWrittenChangeToTheDpopStore()
    {
        var requirement = Requirement(out _);
        var proof = Proof();

        var (_, events) = await ServeHttp1Async(Get("DPoP " + Token, proof), requirement);

        var accepted = events.Events.OfType<DpopEvent>().Single();
        var change = events.Events.OfType<StoreChangedEvent>().Single();
        Assert.AreEqual(DpopEvent.ProofAccepted, accepted.Action);
        Assert.AreEqual("/file.txt", accepted.Path);
        Assert.AreEqual(Thumbprint(), accepted.Thumbprint);
        Assert.AreEqual(string.Empty, accepted.Reason);
        Assert.IsNotNull(accepted.ExchangeId);
        Assert.AreEqual(new StoreName("dpop"), change.Store);
        Assert.AreEqual((StoreChangeName)StoreChange.Written, change.Change);
        Assert.AreEqual("proofs/1", change.Name);
        Assert.AreEqual(accepted.ExchangeId, change.ExchangeId);
        AssertHoldsNoSecret(events, proof);
    }

    [TestMethod]
    public async Task ServeAsync_ProofWithAQueryOnTheTarget_PublishesThePathWithoutTheQuery()
    {
        var requirement = Requirement(out _);
        var request = Ascii("GET /file.txt?x=1 HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: DPoP " + Token + "\r\nDPoP: " + Proof() + "\r\n\r\n");

        var (_, events) = await ServeHttp1Async(request, requirement);

        Assert.AreEqual("/file.txt", events.Events.OfType<DpopEvent>().Single().Path);
    }

    [TestMethod]
    public async Task ServeAsync_BearerToken_PublishesTokenRefusedBearerNotAllowed()
    {
        var requirement = Requirement(out _);

        var (_, events) = await ServeHttp1Async(Get("Bearer " + Token), requirement);

        var refused = events.Events.OfType<DpopEvent>().Single();
        Assert.AreEqual(DpopEvent.TokenRefused, refused.Action);
        Assert.AreEqual("bearer-not-allowed", refused.Reason);
        Assert.AreEqual(string.Empty, refused.Thumbprint);
        AssertHoldsNoSecret(events);
    }

    [TestMethod]
    public async Task ServeAsync_NoSchemeOfDpop_PublishesNoDpopEvent()
    {
        var requirement = Requirement(out _);

        var (_, events) = await ServeHttp1Async(Get(null), requirement);

        Assert.IsEmpty(events.Events.OfType<DpopEvent>());
    }

    [TestMethod]
    public async Task ServeAsync_NoProof_PublishesProofRefusedWithItsReasonName()
    {
        var requirement = Requirement(out _);

        var (_, events) = await ServeHttp1Async(Get("DPoP " + Token), requirement);

        var refused = events.Events.OfType<DpopEvent>().Single();
        Assert.AreEqual(DpopEvent.ProofRefused, refused.Action);
        Assert.AreEqual("proof-missing", refused.Reason);
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    public async Task ServeAsync_ReplayedProof_PublishesProofRefusedJtiReplayedAndNoSecondWrittenChange()
    {
        var requirement = Requirement(out _);
        var proof = Proof();
        await ServeHttp1Async(Get("DPoP " + Token, proof), requirement);

        var (_, events) = await ServeHttp1Async(Get("DPoP " + Token, proof), requirement);

        var refused = events.Events.OfType<DpopEvent>().Single();
        Assert.AreEqual("jti-replayed", refused.Reason);
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    public async Task ServeAsync_NoncesOnAndNoNonce_PublishesProofRefusedNonceRequiredThenNonceIssuedWithoutTheNonce()
    {
        var requirement = Requirement(out var clock, nonces: true);

        var (written, events) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), requirement, clock);

        var published = events.Events.OfType<DpopEvent>().ToArray();
        CollectionAssert.AreEqual(new[] { DpopEvent.ProofRefused, DpopEvent.NonceIssued }, published.Select(e => e.Action).ToArray());
        Assert.AreEqual("nonce-required", published[0].Reason);
        Assert.AreEqual(string.Empty, published[1].Reason);
        AssertHoldsNoSecret(events, Regex(written, "DPoP-Nonce: ([^\r]+)\r\n"));
    }

    [TestMethod]
    public async Task ServeAsync_ValidProofForAnUnknownToken_PublishesTokenRefusedTokenUnknownWithTheKeysThumbprint()
    {
        var requirement = Requirement(out _);

        var (_, events) = await ServeHttp1Async(Get("DPoP wrong", Proof(token: "wrong")), requirement);

        var refused = events.Events.OfType<DpopEvent>().Last();
        Assert.AreEqual(DpopEvent.TokenRefused, refused.Action);
        Assert.AreEqual("token-unknown", refused.Reason);
        Assert.AreEqual(Thumbprint(), refused.Thumbprint);
    }

    [TestMethod]
    public async Task ServeAsync_AnExpiredProviderToken_PublishesTokenRefusedTokenExpired()
    {
        var requirement = Requirement(out var clock);
        var provider = ProviderWithToken("short-lived", null, clock, lifetimeSeconds: 1);
        clock.Advance(TimeSpan.FromSeconds(2));

        var (_, events) = await ServeHttp1Async(Get("DPoP short-lived", Proof(token: "short-lived")), requirement, clock, provider: provider);

        var refused = events.Events.OfType<DpopEvent>().Last();
        Assert.AreEqual(DpopEvent.TokenRefused, refused.Action);
        Assert.AreEqual("token-expired", refused.Reason);
        Assert.AreEqual(Thumbprint(), refused.Thumbprint);
    }

    [TestMethod]
    public async Task ServeAsync_AProviderTokenItNeverHeld_PublishesTokenRefusedTokenUnknown()
    {
        var requirement = Requirement(out var clock);
        var provider = ProviderWithToken("another-token", null, clock);

        var (_, events) = await ServeHttp1Async(Get("DPoP wrong", Proof(token: "wrong")), requirement, clock, provider: provider);

        Assert.AreEqual("token-unknown", events.Events.OfType<DpopEvent>().Last().Reason);
    }

    [TestMethod]
    public async Task ServeAsync_ATokenEndpointRequestWithAProof_PublishesTokenBoundWithTheKeyAndNoSecret()
    {
        var instanceEvents = new RecordingSurlEventPublisher();
        var clock = new ManualTimeProvider(Now);
        var requirement = new DpopRequirement(clock, new DpopProofPolicy(), new DpopReplaySet(), events: instanceEvents);
        var provider = ProviderOverTokenEndpoint(requirement, clock);
        var proof = TokenProof("tj1");

        var (issued, _) = await ServeHttp1Async(TokenRequest(proof), requirement, clock, provider: provider);

        var bound = instanceEvents.Events.OfType<DpopEvent>().Single();
        Assert.AreEqual(DpopEvent.TokenBound, bound.Action);
        Assert.AreEqual("/oauth2/token", bound.Path);
        Assert.AreEqual(Thumbprint(), bound.Thumbprint);
        Assert.AreEqual(string.Empty, bound.Reason);
        var text = string.Join("|", bound.Action, bound.Path, bound.Thumbprint, bound.Reason);
        Assert.DoesNotContain(Regex(issued, "\"access_token\":\"([^\"]+)\""), text, StringComparison.Ordinal);
        Assert.DoesNotContain(proof, text, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_ProofByAnotherKeyThanTheBoundOne_PublishesTokenRefusedTokenKeyMismatch()
    {
        var requirement = Requirement(out _, bound: ["x".PadRight(43, 'A')]);

        var (_, events) = await ServeHttp1Async(Get("DPoP " + Token, Proof()), requirement);

        var published = events.Events.OfType<DpopEvent>().ToArray();
        CollectionAssert.AreEqual(new[] { DpopEvent.ProofAccepted, DpopEvent.TokenRefused }, published.Select(e => e.Action).ToArray());
        Assert.AreEqual("token-key-mismatch", published[1].Reason);
        Assert.AreEqual(Thumbprint(), published[1].Thumbprint);
    }

    private static void AssertHoldsNoSecret(RecordingSurlEventPublisher events, params string[] secrets)
    {
        foreach (var published in events.Events.OfType<DpopEvent>())
        {
            var text = string.Join("|", published.Action, published.Path, published.Thumbprint, published.Reason);
            Assert.DoesNotContain(Token, text, StringComparison.Ordinal);
            Assert.IsFalse(secrets.Any(secret => text.Contains(secret, StringComparison.Ordinal)));
        }
    }

    private static string Regex(string text, string pattern)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text, pattern);
        Assert.IsTrue(match.Success, "not found: " + pattern);

        return match.Groups[1].Value;
    }

    private static ContentStore Store() => new(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);

    private static UnitTestAuthenticationPolicy Policy(IReadOnlyList<string>? challenges = null) =>
        new(request => request.Fields.Any(field => field.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase) && field.Value == "Bearer " + Token)
            ? new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], "account")
            : new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, challenges ?? [BearerChallenge], null))
        {
            OfferedChallenges = challenges ?? [BearerChallenge],
        };

    private static byte[] Get(string? authorization, string? proof = null)
    {
        var head = "GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n";
        head += authorization is null ? string.Empty : "Authorization: " + authorization + "\r\n";
        head += proof is null ? string.Empty : "DPoP: " + proof + "\r\n";

        return Ascii(head + "\r\n");
    }

    private static DpopRequirement Requirement(out ManualTimeProvider clock, DpopProofPolicy? policy = null, bool nonces = false, IEnumerable<string>? bound = null)
    {
        clock = new ManualTimeProvider(Now);

        return new DpopRequirement(clock, policy ?? new DpopProofPolicy(), new DpopReplaySet(), nonces ? new DpopNonceSource(new SeededDpopRandom(1), clock) : null, bound);
    }

    private string Thumbprint() => JsonWebKey.FromEcdsa(_key).Thumbprint();

    private static Surl.OpenIdProvider.OpenIdProvider ProviderWithToken(string token, string? keyThumbprint, TimeProvider clock, int lifetimeSeconds = 600)
    {
        var tokens = new Surl.OpenIdProvider.OAuth2TokenBook(clock, new Surl.OpenIdProvider.CryptographicProviderRandom());
        tokens.Seed(token, "app", "app", null, lifetimeSeconds, keyThumbprint);
        var clients = new Surl.OpenIdProvider.OAuth2ClientBook();
        clients.Add("app", "s3cret");

        return new Surl.OpenIdProvider.OpenIdProvider(new Surl.OpenIdProvider.ClientCredentialsTokenEndpoint(clients, tokens, 600), tokens);
    }

    private static Surl.OpenIdProvider.OpenIdProvider ProviderOverTokenEndpoint(DpopRequirement requirement, TimeProvider clock)
    {
        var tokens = new Surl.OpenIdProvider.OAuth2TokenBook(clock, new Surl.OpenIdProvider.CryptographicProviderRandom());
        var clients = new Surl.OpenIdProvider.OAuth2ClientBook();
        clients.Add("app", "s3cret");
        var endpoint = new Surl.OpenIdProvider.ClientCredentialsTokenEndpoint(clients, tokens, 600, dpop: requirement.TokenEndpointBinding);

        return new Surl.OpenIdProvider.OpenIdProvider(endpoint, tokens);
    }

    private static byte[] TokenRequest(string proof)
    {
        const string body = "grant_type=client_credentials";
        var head = "POST /oauth2/token HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: Basic YXBwOnMzY3JldA==\r\nContent-Type: application/x-www-form-urlencoded\r\n"
            + "Content-Length: " + body.Length + "\r\nDPoP: " + proof + "\r\n\r\n";

        return Ascii(head + body);
    }

    private string TokenProof(string jti) => SignedProof(_key, $"{{\"jti\":\"{jti}\",\"htm\":\"POST\",\"htu\":\"http://127.0.0.1:18050/oauth2/token\",\"iat\":{Now.ToUnixTimeSeconds()}}}");

    private string ProofBy(ECDsa signer, string token) =>
        SignedProof(signer, $"{{\"jti\":\"jti-{++_jti}\",\"htm\":\"GET\",\"htu\":\"{Url}\",\"iat\":{Now.ToUnixTimeSeconds()},\"ath\":\"{Base64Url.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(token)))}\"}}");

    private static string SignedProof(ECDsa signer, string claims)
    {
        var header = "{\"typ\":\"dpop+jwt\",\"alg\":\"ES256\",\"jwk\":" + JsonWebKey.FromEcdsa(signer).ToJson() + "}";
        var input = Base64Url.Encode(Encoding.UTF8.GetBytes(header)) + "." + Base64Url.Encode(Encoding.UTF8.GetBytes(claims));

        return input + "." + Base64Url.Encode(signer.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    private string Proof(string? htu = null, string token = Token, string? nonce = null)
    {
        var claims = $"{{\"jti\":\"jti-{++_jti}\",\"htm\":\"GET\",\"htu\":\"{htu ?? Url}\",\"iat\":{Now.ToUnixTimeSeconds()},\"ath\":\"{Base64Url.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(token)))}\""
            + (nonce is null ? string.Empty : $",\"nonce\":\"{nonce}\"") + "}";
        var header = "{\"typ\":\"dpop+jwt\",\"alg\":\"ES256\",\"jwk\":" + JsonWebKey.FromEcdsa(_key).ToJson() + "}";
        var input = Base64Url.Encode(Encoding.UTF8.GetBytes(header)) + "." + Base64Url.Encode(Encoding.UTF8.GetBytes(claims));
        var signature = _key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return input + "." + Base64Url.Encode(signature);
    }

    private Task<(string Written, RecordingSurlEventPublisher Events)> ServeHttp1Async(
        byte[] request, DpopRequirement requirement, ManualTimeProvider? clock = null, IReadOnlyList<string>? challenges = null, Surl.OpenIdProvider.OpenIdProvider? provider = null) =>
        ServeAsync(new HttpProtocolServer(Store(), Policy(challenges), false, []) { Dpop = requirement, OpenIdProvider = provider }, request, clock);

    private async Task<(string Written, RecordingSurlEventPublisher Events)> ServeAsync(HttpProtocolServer server, byte[] request, ManualTimeProvider? clock = null)
    {
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));
        var events = new RecordingSurlEventPublisher();
        var context = Context(new RecordingExchangeLog(), clock ?? new ManualTimeProvider(Now), TestContext.CancellationToken) with { Events = events };

        await server.ServeAsync(connection, context);

        return (Latin1(connection.WrittenBytes), events);
    }

    private sealed class Challenging(IReadOnlyList<string> challenges) : IHttpAuthenticationSession
    {
        public ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public IReadOnlyList<string> CreateChallenges() => challenges;
    }
}
