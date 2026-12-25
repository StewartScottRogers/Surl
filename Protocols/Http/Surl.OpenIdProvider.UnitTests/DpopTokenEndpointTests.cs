using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Surl.Dpop;
using Surl.HttpServing;
using Surl.Jose;
using Surl.Protocol.Abstractions;

namespace Surl.OpenIdProvider;

/// <summary>
/// RFC 9449 section 5 at the token endpoint (ADR-0223 decision 5): a valid proof gets a token of type <c>DPoP</c> bound to the proof's
/// key, a refused one is <c>invalid_dpop_proof</c> or <c>use_dpop_nonce</c>, a request with no proof is Bearer, and a public client's
/// refresh token is bound to the key while a confidential client's is not.
/// </summary>
[TestClass]
public sealed class DpopTokenEndpointTests
{
    private const string Basic = "Basic czZCaGRSa3F0MzpnWDFmQmF0M2JW";
    private const string ClientCredentials = "grant_type=client_credentials";
    private const string Htu = "http://auth.example/oauth2/token";

    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ManualTimeProvider clock = new(Start);

    [TestCleanup]
    public void DisposeKeys()
    {
        key.Dispose();
        otherKey.Dispose();
    }

    [TestMethod]
    public async Task AnswerAsync_OneValidProof_AnswersTokenTypeDpopAndBindsTheTokenToTheKey()
    {
        var (endpoint, tokens, _) = Make();

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j1")), CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(answer, "token_type"));
        var lookup = tokens.Lookup(DeviceFlowHarness.MemberOf(answer, "access_token"));
        Assert.AreEqual(OAuth2TokenState.Live, lookup.State);
        Assert.AreEqual(DpopProofForge.Thumbprint(key), lookup.KeyThumbprint);
    }

    [TestMethod]
    public async Task AnswerAsync_AJwtAccessTokenForAProof_CarriesTheKeyThumbprintAsCnfJkt()
    {
        var jwtIssuer = new OAuth2JwtIssuer(clock, new FixedProviderRandom());
        var (endpoint, _, _) = Make(jwtIssuer: jwtIssuer);

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j1")), CancellationToken.None, "https://issuer.example");

        var payload = Jws.Verify(DeviceFlowHarness.MemberOf(answer, "access_token"), jwtIssuer.PublicKey).Payload;
        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(answer, "token_type"));
        Assert.AreEqual(DpopProofForge.Thumbprint(key), JsonDocument.Parse(payload).RootElement.GetProperty("cnf").GetProperty("jkt").GetString());
    }

    [TestMethod]
    public async Task AnswerAsync_AJwtAccessTokenWithNoProof_HasNoCnf()
    {
        var jwtIssuer = new OAuth2JwtIssuer(clock, new FixedProviderRandom());
        var (endpoint, _, _) = Make(jwtIssuer: jwtIssuer);

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials), CancellationToken.None, "https://issuer.example");

        var payload = Jws.Verify(DeviceFlowHarness.MemberOf(answer, "access_token"), jwtIssuer.PublicKey).Payload;
        Assert.IsFalse(JsonDocument.Parse(payload).RootElement.TryGetProperty("cnf", out _));
    }

    [TestMethod]
    public async Task AnswerAsync_NoDpopHeader_AnswersAnUnboundBearerToken()
    {
        var (endpoint, tokens, _) = Make();

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials), CancellationToken.None);

        Assert.AreEqual("Bearer", DeviceFlowHarness.MemberOf(answer, "token_type"));
        Assert.IsNull(tokens.Lookup(DeviceFlowHarness.MemberOf(answer, "access_token")).KeyThumbprint);
    }

    [TestMethod]
    public async Task AnswerAsync_ADpopHeaderWhenDpopIsOff_IsIgnored()
    {
        var (endpoint, tokens, _) = Make(withDpop: false);

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, "not-a-proof"), CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("Bearer", DeviceFlowHarness.MemberOf(answer, "token_type"));
        Assert.IsNull(tokens.Lookup(DeviceFlowHarness.MemberOf(answer, "access_token")).KeyThumbprint);
    }

    [TestMethod]
    [DataRow("not-a-proof")]
    [DataRow("")]
    public async Task AnswerAsync_AnInvalidProof_Is400InvalidDpopProofWithNoNonce(string proof)
    {
        var (endpoint, _, _) = Make();

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, proof), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.AreEqual("invalid_dpop_proof", DeviceFlowHarness.ErrorOf(answer));
        Assert.IsNull(CodeFlowHarness.Field(answer, "DPoP-Nonce"));
    }

    [TestMethod]
    public async Task AnswerAsync_AProofForAnotherMethodOrUrlOrARepeatedOne_IsInvalidDpopProof()
    {
        var (endpoint, _, _) = Make();

        var otherMethod = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j1", htm: "GET")), CancellationToken.None);
        var otherUrl = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor("http://auth.example/other", "j2")), CancellationToken.None);
        var good = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j3")), CancellationToken.None);
        var proof = ProofFor(Htu, "j4");
        var first = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, proof), CancellationToken.None);
        var replay = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, proof), CancellationToken.None);
        var twoProofs = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j5"), ProofFor(Htu, "j6")), CancellationToken.None);

        Assert.AreEqual("invalid_dpop_proof", DeviceFlowHarness.ErrorOf(otherMethod));
        Assert.AreEqual("invalid_dpop_proof", DeviceFlowHarness.ErrorOf(otherUrl));
        Assert.AreEqual(200, good.Status.Code);
        Assert.AreEqual(200, first.Status.Code);
        Assert.AreEqual("invalid_dpop_proof", DeviceFlowHarness.ErrorOf(replay));
        Assert.AreEqual("invalid_dpop_proof", DeviceFlowHarness.ErrorOf(twoProofs));
    }

    [TestMethod]
    public async Task AnswerAsync_NoncesOnAndNoNonceInTheProof_Is400UseDpopNonceWithTheAuthorizationServersNonce()
    {
        var (endpoint, _, nonces) = Make(withNonces: true);

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j1")), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.AreEqual("use_dpop_nonce", DeviceFlowHarness.ErrorOf(answer));
        Assert.AreEqual(nonces!.Current(DpopNonceLabel.AuthorizationServer), CodeFlowHarness.Field(answer, "DPoP-Nonce"));
        Assert.AreEqual(1, answer.Fields.Count(field => field.Key == "DPoP-Nonce"));
    }

    [TestMethod]
    public async Task AnswerAsync_TheNonceSuppliedInTheProof_IsServedAndTheResourceServersNonceIsNot()
    {
        var (endpoint, _, nonces) = Make(withNonces: true);
        var authorizationServerNonce = nonces!.Current(DpopNonceLabel.AuthorizationServer);
        var resourceServerNonce = nonces.Current(DpopNonceLabel.ResourceServer);

        var wrong = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j1", nonce: resourceServerNonce)), CancellationToken.None);
        var served = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j2", nonce: authorizationServerNonce)), CancellationToken.None);

        Assert.AreNotEqual(authorizationServerNonce, resourceServerNonce);
        Assert.AreEqual("use_dpop_nonce", DeviceFlowHarness.ErrorOf(wrong));
        Assert.AreEqual(200, served.Status.Code);
        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(served, "token_type"));
    }

    [TestMethod]
    public async Task AnswerAsync_NoncesOnAndNoDpopHeader_StillAnswersABearerToken()
    {
        var (endpoint, _, _) = Make(withNonces: true);

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials), CancellationToken.None);

        Assert.AreEqual("Bearer", DeviceFlowHarness.MemberOf(answer, "token_type"));
    }

    [TestMethod]
    public async Task AnswerAsync_TheSchemeIsTheListenersAndTheHostIsTheRequests_SoAnHttpsProofForTheHostMatches()
    {
        var (endpoint, tokens, _) = Make();
        var provider = ProviderOver(endpoint, tokens);
        var proof = ProofFor("https://auth.example/oauth2/token", "j1");
        var wrongScheme = ProofFor("http://auth.example/oauth2/token", "j2");

        var served = await provider.AnswerAsync(HostRequest(proof), CancellationToken.None, "https://127.0.0.1:8443");
        var refused = await provider.AnswerAsync(HostRequest(wrongScheme), CancellationToken.None, "https://127.0.0.1:8443");
        var unknownListener = await provider.AnswerAsync(HostRequest(ProofFor(Htu, "j3")), CancellationToken.None);

        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(served, "token_type"));
        Assert.AreEqual("invalid_dpop_proof", DeviceFlowHarness.ErrorOf(refused));
        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(unknownListener, "token_type"));
    }

    [TestMethod]
    public async Task AnswerAsync_AProofWithNoHostAtAll_IsInvalidDpopProof()
    {
        var (endpoint, _, _) = Make();
        var request = new HttpRequest(
            "POST", "/oauth2/token", null, [new("Content-Type", "application/x-www-form-urlencoded"), new("Authorization", Basic), new("DPoP", ProofFor(Htu, "j1"))],
            new FakeRequestBody(ClientCredentials));

        var answer = await endpoint.AnswerAsync(request, CancellationToken.None);

        Assert.AreEqual("invalid_dpop_proof", DeviceFlowHarness.ErrorOf(answer));
    }

    [TestMethod]
    public async Task KeyThumbprintOf_ABoundTokenAnUnboundOneAndAnUnknownOne_AreTheKeyNullAndNull()
    {
        var (endpoint, tokens, _) = Make();
        var provider = ProviderOver(endpoint, tokens);
        var unbound = await endpoint.AnswerAsync(Request(Basic, ClientCredentials), CancellationToken.None);
        var unboundKey = provider.KeyThumbprintOf(Encoding.Latin1.GetBytes(DeviceFlowHarness.MemberOf(unbound, "access_token")));
        var bound = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, ProofFor(Htu, "j1")), CancellationToken.None);

        var boundKey = provider.KeyThumbprintOf(Encoding.Latin1.GetBytes(DeviceFlowHarness.MemberOf(bound, "access_token")));
        var unknownKey = provider.KeyThumbprintOf("nobody"u8);

        Assert.AreEqual(DpopProofForge.Thumbprint(key), boundKey);
        Assert.IsNull(unknownKey);
        Assert.IsNull(unboundKey);
        Assert.AreEqual("Bearer", DeviceFlowHarness.MemberOf(unbound, "token_type"));
    }

    [TestMethod]
    public async Task CodeExchange_APublicClientWithAProof_BindsTheAccessAndTheRefreshTokenToTheKey()
    {
        var harness = Code(out var refreshes);
        var answer = await Exchange(harness, "pub", "j1");

        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(answer, "token_type"));
        Assert.AreEqual(DpopProofForge.Thumbprint(key), harness.Tokens.Lookup(DeviceFlowHarness.MemberOf(answer, "access_token")).KeyThumbprint);
        Assert.AreEqual(DpopProofForge.Thumbprint(key), refreshes.Snapshot().RefreshTokens.Single().KeyThumbprint);
    }

    [TestMethod]
    public async Task CodeExchange_AConfidentialClientWithAProof_BindsTheAccessTokenButNotTheRefreshToken()
    {
        var harness = Code(out var refreshes);
        var answer = await Exchange(harness, "app", "j1");

        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(answer, "token_type"));
        Assert.IsNull(refreshes.Snapshot().RefreshTokens.Single().KeyThumbprint);
    }

    [TestMethod]
    public async Task Refresh_ABoundRefreshTokenWithAProofByTheSameKey_GivesANewBoundPairAndSpendsTheOld()
    {
        var harness = Code(out var refreshes);
        var refreshToken = DeviceFlowHarness.MemberOf(await Exchange(harness, "pub", "j1"), "refresh_token");

        var answer = await Refresh(harness, refreshToken, "j2", key);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(answer, "token_type"));
        Assert.AreEqual(DpopProofForge.Thumbprint(key), refreshes.Snapshot().RefreshTokens.Last().KeyThumbprint);
        Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(await Refresh(harness, refreshToken, "j3", key)));
    }

    [TestMethod]
    public async Task Refresh_ABoundRefreshTokenWithAProofByAnotherKeyOrNone_IsInvalidGrantAndIsNotSpent()
    {
        var harness = Code(out _);
        var refreshToken = DeviceFlowHarness.MemberOf(await Exchange(harness, "pub", "j1"), "refresh_token");

        var otherKeyAnswer = await Refresh(harness, refreshToken, "j2", otherKey);
        var noProof = await harness.ExchangeAsync($"grant_type=refresh_token&refresh_token={refreshToken}&client_id=pub");
        var stillGood = await Refresh(harness, refreshToken, "j3", key);

        Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(otherKeyAnswer));
        Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(noProof));
        Assert.AreEqual(200, stillGood.Status.Code);
    }

    [TestMethod]
    public async Task Refresh_AConfidentialClientsRefreshToken_IsNotBoundSoAnyKeyOrNoProofRefreshesIt()
    {
        var harness = Code(out _);
        var refreshToken = DeviceFlowHarness.MemberOf(await Exchange(harness, "app", "j1"), "refresh_token");

        var byOtherKey = await Refresh(harness, refreshToken, "j2", otherKey, "app");

        Assert.AreEqual(200, byOtherKey.Status.Code);
        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(byOtherKey, "token_type"));
        var next = DeviceFlowHarness.MemberOf(byOtherKey, "refresh_token");
        var noProof = await harness.ExchangeAsync($"grant_type=refresh_token&refresh_token={next}", CodeFlowHarness.BasicApp);
        Assert.AreEqual(200, noProof.Status.Code);
        Assert.AreEqual("Bearer", DeviceFlowHarness.MemberOf(noProof, "token_type"));
    }

    [TestMethod]
    public async Task Refresh_AnUnboundRefreshTokenOfAPublicClientWithAProof_BindsTheNewPairToTheKey()
    {
        var harness = Code(out var refreshes);
        var refreshToken = DeviceFlowHarness.MemberOf(await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(await harness.CodeAsync("pub"))), "refresh_token");

        var answer = await Refresh(harness, refreshToken, "j2", key);

        Assert.AreEqual("DPoP", DeviceFlowHarness.MemberOf(answer, "token_type"));
        Assert.AreEqual(DpopProofForge.Thumbprint(key), refreshes.Snapshot().RefreshTokens.Last().KeyThumbprint);
    }

    [TestMethod]
    public void TokenBook_ABoundToken_KeepsItsKeyThroughRevokeSnapshotAndRestore()
    {
        var tokens = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var issued = tokens.Issue("app", "app", null, 60, "THUMB");
        var seeded = tokens.Seed("known", "app", "app", null, 60, "SEEDED");
        tokens.Revoke(issued.Id);

        var restored = new OAuth2TokenBook(clock, new FixedProviderRandom());
        restored.Restore(tokens.Snapshot());

        Assert.AreEqual("THUMB", issued.KeyThumbprint);
        Assert.AreEqual("SEEDED", seeded.KeyThumbprint);
        Assert.AreEqual(OAuth2TokenState.Revoked, tokens.Lookup(issued.Value).State);
        Assert.AreEqual("THUMB", tokens.Lookup(issued.Value).KeyThumbprint);
        Assert.AreEqual("SEEDED", restored.Lookup("known").KeyThumbprint);
    }

    [TestMethod]
    public void RefreshTokenBook_ABoundToken_IsRedeemedOnlyWithItsKeyAndKeepsItThroughSnapshotAndRestore()
    {
        var refreshes = new OAuth2RefreshTokenBook(clock, new SequentialProviderRandom());
        var bound = refreshes.Issue("pub", "alice", null, "THUMB");
        var restored = new OAuth2RefreshTokenBook(clock, new SequentialProviderRandom());
        restored.Restore(refreshes.Snapshot());

        Assert.AreEqual(OAuth2RefreshOutcome.Invalid, refreshes.Redeem(bound.Value, "pub", null).Outcome);
        Assert.AreEqual(OAuth2RefreshOutcome.Invalid, refreshes.Redeem(bound.Value, "pub", null, "OTHER").Outcome);
        Assert.AreEqual(OAuth2RefreshOutcome.Redeemed, restored.Redeem(bound.Value, "pub", null, "THUMB").Outcome);
        Assert.AreEqual("THUMB", refreshes.Snapshot().RefreshTokens.Single().KeyThumbprint);
    }

    [TestMethod]
    public async Task AnswerAsync_ABoundToken_PublishesOneTokenBoundEventWithTheKeyAndNoSecret()
    {
        var events = new CollectingEventPublisher();
        var (endpoint, _, _) = Make(events: events);
        var proof = ProofFor(Htu, "j1");

        var answer = await endpoint.AnswerAsync(Request(Basic, ClientCredentials, proof), CancellationToken.None);

        var published = events.Published.OfType<DpopEvent>().Single();
        Assert.AreEqual(DpopEvent.TokenBound, published.Action);
        Assert.AreEqual("/oauth2/token", published.Path);
        Assert.AreEqual(DpopProofForge.Thumbprint(key), published.Thumbprint);
        Assert.AreEqual(string.Empty, published.Reason);
        Assert.IsNull(published.ExchangeId);
        var text = string.Join("|", published.Action, published.Path, published.Thumbprint, published.Reason);
        Assert.DoesNotContain(DeviceFlowHarness.MemberOf(answer, "access_token"), text, StringComparison.Ordinal);
        Assert.DoesNotContain(proof, text, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task AnswerAsync_ABoundTokenInAnExchange_NamesTheExchangeInTheTokenBoundEvent()
    {
        var events = new CollectingEventPublisher();
        var (endpoint, tokens, _) = Make(events: events);
        var provider = ProviderOver(endpoint, tokens);

        await provider.AnswerAsync(HostRequest(ProofFor(Htu, "j1")), CancellationToken.None, exchangeId: 7);

        Assert.AreEqual(7L, events.Published.OfType<DpopEvent>().Single().ExchangeId);
    }

    [TestMethod]
    public async Task AnswerAsync_NoProofOrARefusedProof_PublishesNothing()
    {
        var events = new CollectingEventPublisher();
        var (endpoint, _, _) = Make(events: events);

        await endpoint.AnswerAsync(Request(Basic, ClientCredentials), CancellationToken.None);
        await endpoint.AnswerAsync(Request(Basic, ClientCredentials, "not-a-proof"), CancellationToken.None);

        Assert.IsEmpty(events.Published);
    }

    [TestMethod]
    public async Task AnswerAsync_AProofAndAFailedGrant_PublishesNothing()
    {
        var events = new CollectingEventPublisher();
        var (endpoint, _, _) = Make(events: events);

        var answer = await endpoint.AnswerAsync(Request(Basic, "grant_type=client_credentials&scope=a%22b", ProofFor(Htu, "j1")), CancellationToken.None);

        Assert.AreNotEqual(200, answer.Status.Code);
        Assert.IsEmpty(events.Published);
    }

    [TestMethod]
    public void PublishTokenBound_ATargetWithAQuery_PublishesThePathWithoutIt()
    {
        var events = new CollectingEventPublisher();
        var binding = new OAuth2DpopBinding(new DpopProofChecker(clock, new DpopProofPolicy(), new DpopReplaySet()), events: events);

        binding.PublishTokenBound(new HttpRequest("POST", "/oauth2/token?x=1", "auth.example", [], new FakeRequestBody(string.Empty)), "THUMB", null);

        Assert.AreEqual("/oauth2/token", events.Published.OfType<DpopEvent>().Single().Path);
    }

    private sealed class CollectingEventPublisher : ISurlEventPublisher
    {
        public List<SurlEvent> Published { get; } = [];

        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent) => Published.Add(surlEvent);
    }

    private (ClientCredentialsTokenEndpoint Endpoint, OAuth2TokenBook Tokens, DpopNonceSource? Nonces) Make(
        bool withDpop = true, bool withNonces = false, OAuth2JwtIssuer? jwtIssuer = null, ISurlEventPublisher? events = null)
    {
        var clients = new OAuth2ClientBook();
        clients.Add("s6BhdRkqt3", "gX1fBat3bV");
        var tokens = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var nonces = withNonces ? new DpopNonceSource(new SeededDpopRandom(7), clock) : null;
        var binding = withDpop ? new OAuth2DpopBinding(new DpopProofChecker(clock, new DpopProofPolicy(), new DpopReplaySet()), nonces, events) : null;

        return (new ClientCredentialsTokenEndpoint(clients, tokens, 3600, jwtIssuer, dpop: binding), tokens, nonces);
    }

    private static OpenIdProvider ProviderOver(ClientCredentialsTokenEndpoint endpoint, OAuth2TokenBook tokens) => new(endpoint, tokens);

    private CodeFlowHarness Code(out OAuth2RefreshTokenBook refreshes)
    {
        refreshes = new OAuth2RefreshTokenBook(clock, new SequentialProviderRandom());
        var binding = new OAuth2DpopBinding(new DpopProofChecker(clock, new DpopProofPolicy(), new DpopReplaySet()));

        return new CodeFlowHarness(refreshTokens: refreshes, dpop: binding, clock: clock);
    }

    private async Task<HttpAnswer> Exchange(CodeFlowHarness harness, string clientId, string jti)
    {
        var code = await harness.CodeAsync(clientId);
        var proof = ProofFor("https://auth.example/oauth2/token", jti);
        KeyValuePair<string, string>[] fields = [new("Host", "auth.example"), new("DPoP", proof)];

        return clientId == "pub"
            ? await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code), extraFields: fields)
            : await harness.ExchangeAsync(
                $"grant_type=authorization_code&code={code}&redirect_uri={Uri.EscapeDataString(CodeFlowHarness.RedirectUri)}&code_verifier={PkceTests.AppendixBVerifier}",
                CodeFlowHarness.BasicApp,
                extraFields: fields);
    }

    private Task<HttpAnswer> Refresh(CodeFlowHarness harness, string refreshToken, string jti, ECDsa signer, string clientId = "pub")
    {
        KeyValuePair<string, string>[] fields = [new("Host", "auth.example"), new("DPoP", DpopProofForge.Proof(signer, "https://auth.example/oauth2/token", Now(), jti))];

        return clientId == "pub"
            ? harness.ExchangeAsync($"grant_type=refresh_token&refresh_token={refreshToken}&client_id=pub", extraFields: fields)
            : harness.ExchangeAsync($"grant_type=refresh_token&refresh_token={refreshToken}", CodeFlowHarness.BasicApp, extraFields: fields);
    }

    private long Now() => clock.GetUtcNow().ToUnixTimeSeconds();

    private string ProofFor(string htu, string jti, string htm = "POST", string? nonce = null) =>
        DpopProofForge.Proof(key, htu, Now(), jti, htm, nonce);

    private static HttpRequest Request(string? authorization, string body, params string[] proofs)
    {
        List<KeyValuePair<string, string>> fields = [new("Content-Type", "application/x-www-form-urlencoded")];
        if (authorization is not null)
        {
            fields.Add(new("Authorization", authorization));
        }

        fields.AddRange(proofs.Select(proof => new KeyValuePair<string, string>("DPoP", proof)));

        return new HttpRequest("POST", "/oauth2/token", "auth.example", fields, new FakeRequestBody(body));
    }

    private static HttpRequest HostRequest(string proof) =>
        new(
            "POST",
            "/oauth2/token",
            null,
            [new("Content-Type", "application/x-www-form-urlencoded"), new("Authorization", Basic), new("Host", "auth.example"), new("DPoP", proof)],
            new FakeRequestBody(ClientCredentials));
}
