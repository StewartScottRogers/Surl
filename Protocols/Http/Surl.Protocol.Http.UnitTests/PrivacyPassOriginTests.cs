using System.Buffers;
using System.Text;
using Surl.Content;
using Surl.Http2;
using Surl.Http3;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// The Privacy Pass origin (ADR-0224 decision 4, RFC 9577 sections 2.1 and 2.2): a chosen path answers <c>401</c> with a <c>PrivateToken</c>
/// challenge until a request carries a token for that challenge that verifies and is unspent; the same handler answers over HTTP/1.1, HTTP/2 and HTTP/3.
/// </summary>
[TestClass]
public sealed partial class PrivacyPassOriginTests
{
    private const string Host = "origin.example";

    private const string Path = "/file.txt";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Cancel => TestContext.CancellationToken;

    private static TokenIssuer Issuer { get; } = PrivacyPassTestKeys.Issuer();

    private static TokenIssuer OtherIssuer { get; } = new(PrivacyPassTestKeys.Broken);

    private static PrivacyPassOriginRequirement Origin(string path = Path, string? issuerName = null, PrivacyPassSpentTokens? spent = null) =>
        new(Issuer.TokenKey, [path], issuerName, spent);

    private static TokenChallenge ChallengeFor(string path = Path, string host = Host, string? issuerName = null)
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(issuerName ?? host, path, host, out var challenge));

        return challenge!;
    }

    private static Token TokenFor(TokenChallenge challenge, int seed = 1, TokenIssuer? issuer = null)
    {
        issuer ??= Issuer;
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(seed, "client"));
        var pending = requester.BeginIssuance(challenge, issuer.TokenKey);
        Assert.AreEqual(IssuanceFault.None, issuer.Issue(pending.Request.Encode(), out var response));
        Assert.IsTrue(requester.TryFinishIssuance(pending, response, out var token));

        return token!;
    }

    // RFC 9577 section 2.1.2: base64url (RFC 4648 section 5) with padding.
    private static string PaddedBase64Url(byte[] bytes) => Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_');

    private static string Header(Token token) => PrivateTokenHeaders.FormatAuthorization(token);

    private sealed class AnnouncedBody : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => 3;

        public bool IsReadable => false;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(System.Security.Cryptography.IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The body was read.");

        public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The body was read.");
    }

    private static HttpRequest Get(string path = Path, string? authorization = null, string method = "GET", string? host = Host, IHttpRequestBody? body = null, string? authority = null)
    {
        List<KeyValuePair<string, string>> fields = [];
        if (host is not null)
        {
            fields.Add(new("Host", host));
        }

        if (authorization is not null)
        {
            fields.Add(new("Authorization", authorization));
        }

        return new HttpRequest(method, path, authority, fields, body ?? new CompressionDictionaryRulesTests.NoBody());
    }

    private (IHttpRequestHandler Handler, RecordingExchangeLog Log) HandlerOf(PrivacyPassOriginRequirement origin, ScriptedFaultPlan? plan = null, IAuthenticationPolicy? policy = null, ScriptedHttpResponses? routes = null, RecordingSurlEventPublisher? events = null)
    {
        var log = new RecordingExchangeLog();
        var context = Context(log, new FixedTimeProvider(Now), Cancel);
        if (plan is not null)
        {
            context = context with { Faults = plan, Events = new RecordingSurlEventPublisher() };
        }

        if (events is not null)
        {
            context = context with { Events = events };
        }

        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var answerer = new HttpRequestAnswerer(context, store, (policy ?? new AnonymousAuthenticationPolicy()).StartHttpConnection(null), scriptedResponses: routes);

        return (new PrivacyPassOriginHandler(answerer, answerer, origin), log);
    }

    private async Task<HttpAnswer> AnswerAsync(HttpRequest request, PrivacyPassOriginRequirement? origin = null, ScriptedFaultPlan? plan = null, IAuthenticationPolicy? policy = null, ScriptedHttpResponses? routes = null, RecordingSurlEventPublisher? events = null) =>
        await HandlerOf(origin ?? Origin(), plan, policy, routes, events).Handler.AnswerAsync(request, Cancel);

    private static string FieldOf(HttpAnswer answer, string name) => answer.Fields.Single(field => field.Key == name).Value;

    private static string TextOf(HttpAnswer answer) => Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);

    private static void AssertChallenge(HttpAnswer answer, PrivacyPassOriginRequirement origin, TokenChallenge challenge)
    {
        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        Assert.AreEqual($"PrivateToken challenge=\"{PaddedBase64Url(challenge.Encode())}\", token-key=\"{origin.TokenKey!.EncodeBase64Url()}\"", FieldOf(answer, "WWW-Authenticate"));
        Assert.AreEqual("no-store", FieldOf(answer, "Cache-Control"));
        Assert.AreEqual("text/plain; charset=utf-8", FieldOf(answer, "Content-Type"));
        Assert.AreEqual("private token required", TextOf(answer));
        Assert.AreEqual("22", FieldOf(answer, "Content-Length"));
    }

    [TestMethod]
    public async Task AnswerAsync_ChosenPathWithoutAToken_Is401WithTheChallengeByteForByte()
    {
        var origin = Origin();

        var answer = await AnswerAsync(Get(), origin);

        AssertChallenge(answer, origin, ChallengeFor());
        Assert.IsFalse(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_TheChallenge_NamesTheHostAsIssuerAndOriginAndTheSha256OfThePath()
    {
        var answer = await AnswerAsync(Get(host: "Origin.Example:8080"), Origin());

        var parameters = PrivateTokenHeaders.ReadChallenges(FieldOf(answer, "WWW-Authenticate")).Single();
        Assert.IsTrue(TokenChallenge.TryParse(parameters.ChallengeBytes, out var challenge));
        Assert.AreEqual(2, challenge!.TokenType);
        Assert.AreEqual("origin.example:8080", challenge.IssuerName);
        Assert.AreEqual("origin.example:8080", challenge.OriginInfo);
        CollectionAssert.AreEqual(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Path)), challenge.RedemptionContext.ToArray());
        Assert.IsNull(parameters.MaxAgeSeconds);
    }

    [TestMethod]
    public async Task AnswerAsync_AConfiguredIssuerName_IsTheIssuerNameOfEveryChallenge()
    {
        var origin = Origin(issuerName: "Issuer.Example");

        var answer = await AnswerAsync(Get(), origin);

        AssertChallenge(answer, origin, ChallengeFor(issuerName: "issuer.example"));
    }

    [TestMethod]
    public async Task AnswerAsync_HttpTwoAuthorityWithNoHostField_NamesTheAuthority()
    {
        var origin = Origin();

        var answer = await AnswerAsync(Get(host: null, authority: "h2.example:9"), origin);

        AssertChallenge(answer, origin, ChallengeFor(host: "h2.example:9"));
    }

    [TestMethod]
    public async Task AnswerAsync_ChosenPathHead_HasTheHeadOfTheChallengeAndNoBody()
    {
        var answer = await AnswerAsync(Get(method: "HEAD"));

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        Assert.AreEqual(HttpAnswerBody.None, answer.Body);
        Assert.AreEqual("22", FieldOf(answer, "Content-Length"));
        StringAssert.StartsWith(FieldOf(answer, "WWW-Authenticate"), "PrivateToken challenge=\"");
    }

    [TestMethod]
    public async Task AnswerAsync_ChosenPathWithAnAnnouncedBody_RefusesSoTheConnectionCloses()
    {
        var answer = await AnswerAsync(Get(method: "POST", body: new AnnouncedBody()));

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_ATokenIssuedForTheChallenge_IsServed200AndASecondUseIsRefusedWithAFreshChallenge()
    {
        var origin = Origin();
        var authorization = Header(TokenFor(ChallengeFor()));

        var first = await AnswerAsync(Get(authorization: authorization), origin);
        var second = await AnswerAsync(Get(authorization: authorization), origin);

        Assert.AreEqual(HttpStatus.Ok, first.Status);
        AssertChallenge(second, origin, ChallengeFor());
        Assert.AreEqual(1, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_ATokenWithPaddingStrippedAndNoQuotes_IsServed()
    {
        var authorization = $"privatetoken token={PaddedBase64Url(TokenFor(ChallengeFor()).Encode()).TrimEnd('=')}";

        var answer = await AnswerAsync(Get(authorization: authorization));

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ATokenForAnotherPath_IsRefusedWithAFreshChallengeAndItsNonceIsNotBurned()
    {
        var origin = Origin("/");
        var token = TokenFor(ChallengeFor("/file.txt"));
        var authorization = Header(token);

        var wrongPath = await AnswerAsync(Get("/other.txt", authorization), origin);
        var rightPath = await AnswerAsync(Get("/file.txt", authorization), origin);

        AssertChallenge(wrongPath, origin, ChallengeFor("/other.txt"));
        Assert.AreEqual(HttpStatus.Ok, rightPath.Status);
        Assert.AreEqual(1, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_ATokenSignedByAnotherKey_IsRefusedWithTheSameChallenge()
    {
        var origin = new PrivacyPassOriginRequirement(OtherIssuer.TokenKey, [Path]);
        var tokenFromTheFirstKey = TokenFor(ChallengeFor());

        var answer = await AnswerAsync(Get(authorization: Header(tokenFromTheFirstKey)), origin);

        AssertChallenge(answer, origin, ChallengeFor());
        Assert.AreEqual(0, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_ATokenWithABrokenSignature_IsRefusedAndNotBurned()
    {
        var origin = Origin();
        var bytes = TokenFor(ChallengeFor()).Encode();
        bytes[^1] ^= 1;
        Assert.IsTrue(Token.TryParse(bytes, out var tampered));

        var answer = await AnswerAsync(Get(authorization: Header(tampered!)), origin);

        AssertChallenge(answer, origin, ChallengeFor());
        Assert.AreEqual(0, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_ATokenOfAnotherType_IsRefused()
    {
        var bytes = TokenFor(ChallengeFor()).Encode();
        bytes[1] = 1;
        Assert.IsTrue(Token.TryParse(bytes, out var otherType));

        var answer = await AnswerAsync(Get(authorization: Header(otherType!)));

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
    }

    [TestMethod]
    [DataRow("PrivateToken token=\"AAAA\"")]
    [DataRow("PrivateToken token=\"!!!\"")]
    [DataRow("PrivateToken")]
    [DataRow("PrivateToken challenge=\"AAAA\"")]
    public async Task AnswerAsync_AMalformedPrivateTokenCredential_IsRefusedWithTheChallenge(string authorization)
    {
        var origin = Origin();

        var answer = await AnswerAsync(Get(authorization: authorization), origin);

        AssertChallenge(answer, origin, ChallengeFor());
    }

    [TestMethod]
    [DataRow("Bearer abc")]
    [DataRow("PrivateTokens token=\"AAAA\"")]
    [DataRow("")]
    public async Task AnswerAsync_AnotherSchemeOrNoCredential_IsTheSameChallenge(string authorization)
    {
        var origin = Origin();

        var answer = await AnswerAsync(Get(authorization: authorization), origin);

        AssertChallenge(answer, origin, ChallengeFor());
    }

    [TestMethod]
    public async Task AnswerAsync_TwoAuthorizationFields_AreNoCredential()
    {
        var token = Header(TokenFor(ChallengeFor()));
        var request = Get(authorization: token);
        request = request with { Fields = [.. request.Fields, new("authorization", token)] };

        var answer = await AnswerAsync(request);

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_PathsNotChosen_AreServedAsBefore()
    {
        var origin = Origin("/other.txt");

        var answer = await AnswerAsync(Get(), origin);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.AreEqual(0, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_AFolderPath_CoversEverythingBeneathItAndNotTheFolderWithoutItsSlash()
    {
        var origin = Origin("/folder/");

        var beneath = await AnswerAsync(Get("/folder/file.txt"), origin);
        var sibling = await AnswerAsync(Get("/folder"), origin);

        Assert.AreEqual(HttpStatus.Unauthorized, beneath.Status);
        Assert.AreNotEqual(HttpStatus.Unauthorized, sibling.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_AQueryOnAChosenPath_StillMeetsTheChallenge()
    {
        var origin = Origin();

        var answer = await AnswerAsync(Get("/file.txt?x=1"), origin);

        AssertChallenge(answer, origin, ChallengeFor());
    }

    [TestMethod]
    public async Task AnswerAsync_AValidTokenAtTheCap_Is503MemoryFullAndNotServed()
    {
        var spent = new PrivacyPassSpentTokens();
        var nonce = new byte[32];
        for (var number = 0; number < PrivacyPassSpentTokens.Capacity; number++)
        {
            BitConverter.TryWriteBytes(nonce, number);
            Assert.AreEqual(PrivacyPassSpendOutcome.Spent, spent.Spend(nonce));
        }

        var origin = Origin(spent: spent);
        var authorization = Header(TokenFor(ChallengeFor()));

        var answer = await AnswerAsync(Get(authorization: authorization), origin);

        Assert.AreEqual(503, answer.Status.Code);
        Assert.AreEqual("private token memory full", TextOf(answer));
        Assert.AreEqual("no-store", FieldOf(answer, "Cache-Control"));
        Assert.IsFalse(answer.Fields.Any(field => field.Key == "WWW-Authenticate"));
        Assert.AreEqual(PrivacyPassSpentTokens.Capacity, spent.Count);
        spent.Clear();
        Assert.AreEqual(HttpStatus.Ok, (await AnswerAsync(Get(authorization: authorization), origin)).Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ARouteOnAChosenPath_AnswersOnlyAfterAValidToken()
    {
        var routes = new ScriptedHttpResponses();
        routes.Add("GET", Path, 200, "routed", null, null, null, false);
        var origin = Origin();
        var (handler, _) = HandlerOf(origin, routes: routes);

        var without = await handler.AnswerAsync(Get(), Cancel);
        var with = await handler.AnswerAsync(Get(authorization: Header(TokenFor(ChallengeFor()))), Cancel);

        Assert.AreEqual(HttpStatus.Unauthorized, without.Status);
        Assert.AreEqual("routed", TextOf(with));
    }

    [TestMethod]
    public async Task AnswerAsync_AnErrorFaultOnAChosenPath_AnswersBeforeTheChallengeAndSpendsNoToken()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = Path, Reply = "503" });
        var origin = Origin();
        var authorization = Header(TokenFor(ChallengeFor()));

        var withoutToken = await AnswerAsync(Get(), origin, plan);
        var withToken = await AnswerAsync(Get(authorization: authorization), origin, plan);

        Assert.AreEqual(503, withoutToken.Status.Code);
        Assert.IsFalse(withoutToken.Fields.Any(field => field.Key == "WWW-Authenticate"));
        Assert.AreEqual(503, withToken.Status.Code);
        Assert.AreEqual(0, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_AChosenPathUnderALogin_NeedsATokenAndNoLogin()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, ["Basic realm=\"surl\""], null));
        var origin = Origin();
        var authorization = Header(TokenFor(ChallengeFor()));

        var without = await AnswerAsync(Get(), origin, policy: policy);
        var with = await AnswerAsync(Get(authorization: authorization), origin, policy: policy);

        AssertChallenge(without, origin, ChallengeFor());
        Assert.AreEqual(HttpStatus.Ok, with.Status);
        Assert.IsEmpty(policy.JudgedRequests);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("a b")]
    public async Task AnswerAsync_ARequestWithNoUsableHost_Is400AndMakesNoChallenge(string? host)
    {
        var answer = await AnswerAsync(Get(host: host));

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.IsFalse(answer.Fields.Any(field => field.Key == "WWW-Authenticate"));
    }

    [TestMethod]
    public async Task AnswerAsync_EveryDecision_IsNotedInTheLogWithoutTheTokenValue()
    {
        var origin = Origin();
        var (handler, log) = HandlerOf(origin);
        var token = Header(TokenFor(ChallengeFor()));
        var secret = token["PrivateToken token=\"".Length..^1];

        await handler.AnswerAsync(Get(), Cancel);
        await handler.AnswerAsync(Get(authorization: token), Cancel);
        await handler.AnswerAsync(Get(authorization: token), Cancel);

        var notes = string.Join('\n', log.Notes);
        StringAssert.Contains(notes, "Privacy Pass challenge sent");
        StringAssert.Contains(notes, "Privacy Pass token accepted");
        StringAssert.Contains(notes, "Privacy Pass token refused (already-spent)");
        Assert.DoesNotContain(secret, notes, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_Http11_ChallengesThenServesTheToken()
    {
        var origin = Origin();
        var server = new HttpProtocolServer(new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy()) { PrivacyPassOrigin = origin };
        var first = new InMemoryConnection([Ascii("GET /file.txt HTTP/1.1\r\nHost: origin.example\r\nConnection: close\r\n\r\n")]);
        await server.ServeAsync(first, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Cancel));
        var challenge = ChallengeOf(Latin1(first.WrittenBytes));
        var second = new InMemoryConnection([Ascii($"GET /file.txt HTTP/1.1\r\nHost: origin.example\r\nAuthorization: {Header(TokenFor(challenge))}\r\nConnection: close\r\n\r\n")]);

        await server.ServeAsync(second, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Cancel));

        StringAssert.StartsWith(Latin1(first.WrittenBytes), "HTTP/1.1 401 Unauthorized\r\n");
        StringAssert.StartsWith(Latin1(second.WrittenBytes), "HTTP/1.1 200 OK\r\n");
    }

    private static TokenChallenge ChallengeOf(string responseText)
    {
        var line = responseText.Split("\r\n").Single(text => text.StartsWith("WWW-Authenticate: ", StringComparison.Ordinal));
        var parameters = PrivateTokenHeaders.ReadChallenges(line["WWW-Authenticate: ".Length..]).Single();
        Assert.IsTrue(TokenChallenge.TryParse(parameters.ChallengeBytes, out var challenge));

        return challenge!;
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeStreamAsync_Http2_ChallengesThenServesTheToken()
    {
        var origin = Origin();
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Cancel);
        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var answerer = new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null));
        var handler = new PrivacyPassOriginHandler(answerer, answerer, origin);

        var bare = new Http2TestStream(new Http2RequestHead("GET", Path, "127.0.0.1:18050", [], null, true), isBodyAnnounced: false, Cancel);
        await new Http2StreamAnswerWriter(handler, context).ServeStreamAsync(bare.Stream, Cancel);
        var challenged = Http2TestClient.Responses(bare.Connection.WrittenBytes)[1];
        var parameters = PrivateTokenHeaders.ReadChallenges(challenged.Fields.Single(field => field.Name == "www-authenticate").Value).Single();
        Assert.IsTrue(TokenChallenge.TryParse(parameters.ChallengeBytes, out var challenge));
        var redeem = new Http2TestStream(new Http2RequestHead("GET", Path, "127.0.0.1:18050", [new("authorization", Header(TokenFor(challenge!)))], null, true), isBodyAnnounced: false, Cancel);
        await new Http2StreamAnswerWriter(handler, context).ServeStreamAsync(redeem.Stream, Cancel);
        var served = Http2TestClient.Responses(redeem.Connection.WrittenBytes)[1];

        Assert.AreEqual("401", challenged.Status);
        Assert.AreEqual("127.0.0.1:18050", challenge!.IssuerName);
        Assert.AreEqual("200", served.Status);
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task Http3ProtocolServer_ChallengesThenServesTheToken()
    {
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), PrivacyPassOrigin = Origin() };
        await client.StartAsync(Cancel);

        client.Send(0, client.Request("GET", Path), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Cancel);
        var challenged = client.Response(0);
        var parameters = PrivateTokenHeaders.ReadChallenges(challenged.Fields.Single(field => field.Name == "www-authenticate").Value).Single();
        Assert.IsTrue(TokenChallenge.TryParse(parameters.ChallengeBytes, out var challenge));
        client.Send(4, client.Request("GET", Path, ("authorization", Header(TokenFor(challenge!)))), fin: true);
        await client.UntilAsync(() => client.HasEnded(4), Cancel);

        Assert.AreEqual("401", challenged.Status);
        Assert.AreEqual("200", client.Response(4).Status);
    }

    [TestMethod]
    public void CreateRedactor_PrivateTokenCredential_IsStarsAfterTheSchemeWordInHttp1AndHttp3()
    {
        const string Secret = "AAECAwQFBgcICQ==";
        var output = new ArrayBufferWriter<byte>();
        var h1 = Server().CreateRedactor(new ExchangeRedactionContext(1, "http"));
        h1.Redact(Ascii($"GET /file.txt HTTP/1.1\r\nHost: h\r\nAuthorization: PrivateToken token=\"{Secret}\"\r\n\r\n"), output);
        h1.Flush(output);
        var logged = Encoding.ASCII.GetString(output.WrittenSpan);
        var h3Output = new ArrayBufferWriter<byte>();
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var h3 = Assert.IsInstanceOfType<Http3RequestBytesRedactor>(new Http3ProtocolServer(new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy(), [], key, TimeSpan.Zero).CreateRedactor(new ExchangeRedactionContext(1, "https")));
        h3.RedactDecodedText(Ascii($":method: GET\r\nauthorization: PrivateToken token=\"{Secret}\"\r\n\r\n"), h3Output);

        Assert.DoesNotContain(Secret, logged, StringComparison.Ordinal);
        Assert.Contains("Authorization: PrivateToken ****", logged, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, Encoding.ASCII.GetString(h3Output.WrittenSpan), StringComparison.Ordinal);
    }

    [TestMethod]
    public void Constructor_BadPaths_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new PrivacyPassOriginRequirement(Issuer.TokenKey, []));
        Assert.ThrowsExactly<ArgumentException>(() => new PrivacyPassOriginRequirement(Issuer.TokenKey, ["relative"]));
        Assert.ThrowsExactly<ArgumentException>(() => new PrivacyPassOriginRequirement(Issuer.TokenKey, ["/a?b"]));
        Assert.ThrowsExactly<ArgumentException>(() => new PrivacyPassOriginRequirement(Issuer.TokenKey, ["/a/../b"]));
        Assert.ThrowsExactly<ArgumentException>(() => new PrivacyPassOriginRequirement(Issuer.TokenKey, [null!]));
        Assert.ThrowsExactly<ArgumentException>(() => new PrivacyPassOriginRequirement(Issuer.TokenKey, Enumerable.Range(0, 65).Select(number => $"/p{number}")));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassOriginRequirement(null!, ["/a"]));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassOriginRequirement(Issuer.TokenKey, null!));
        Assert.IsNotNull(new PrivacyPassOriginRequirement(Issuer.TokenKey, Enumerable.Range(0, 64).Select(number => $"/p{number}")));
    }

    [TestMethod]
    public void Claims_NullPath_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Origin().Claims(null!));
    }

    [TestMethod]
    public void SpentTokens_ListsOldestFirstAndClears()
    {
        var spent = new PrivacyPassSpentTokens();

        Assert.AreEqual(PrivacyPassSpendOutcome.Spent, spent.Spend([2]));
        Assert.AreEqual(PrivacyPassSpendOutcome.Spent, spent.Spend([1]));
        Assert.AreEqual(PrivacyPassSpendOutcome.AlreadySpent, spent.Spend([2]));

        CollectionAssert.AreEqual(new[] { "02", "01" }, spent.Nonces().ToArray());
        spent.Clear();
        Assert.AreEqual(0, spent.Count);
        Assert.IsEmpty(spent.Nonces());
    }
}
