using System.Text;
using Surl.Content;
using Surl.OpenIdProvider;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Protocol.Http;

/// <summary>
/// The OpenID provider as <see cref="HttpProtocolServer"/> and <see cref="Http3ProtocolServer"/> host it (ADR-0211, decision 2):
/// the token endpoint answered over HTTP/1.1, HTTP/2 and HTTP/3 (RFC 6749 sections 4.4 and 5), and a live token accepted as a
/// Bearer login (RFC 6750 section 2.1).
/// </summary>
[TestClass]
public sealed class OpenIdProviderServingTests
{
    private const string TokenBody = "grant_type=client_credentials";
    private const string KnownToken = "a-known-token";
    private const string BearerChallenge = "Bearer realm=\"surl\"";
    private static readonly string BasicClient = "Basic " + Convert.ToBase64String("app:s3cret"u8);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_Http1TokenRequest_IsAnsweredFromTheProvider()
    {
        var (provider, _, _) = Provider();

        var (written, _) = await ServeHttp1Async(TokenRequest(), provider, new AnonymousAuthenticationPolicy());

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
        StringAssert.Contains(written, "Content-Type: application/json;charset=UTF-8\r\n");
        StringAssert.Contains(written, "\"token_type\":\"Bearer\",\"expires_in\":3600}");
    }

    [TestMethod]
    public async Task ServeAsync_Http1TokenRequestUnderALoginPolicy_NeedsNoServerLogin()
    {
        var (provider, _, _) = Provider();

        var (written, _) = await ServeHttp1Async(TokenRequest(), provider, LoginPolicy());

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ServeAsync_Http1TokenRequestWithAWrongSecret_IsAnsweredInvalidClient()
    {
        var (provider, _, _) = Provider();
        var request = TokenRequest("Basic " + Convert.ToBase64String("app:wrong"u8));

        var (written, _) = await ServeHttp1Async(request, provider, new AnonymousAuthenticationPolicy());

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "\"error\":\"invalid_client\"");
    }

    [TestMethod]
    public async Task ServeAsync_ClaimedPathWithAFaultRuleChosenError_IsAnsweredWithTheChosenError()
    {
        var (provider, _, _) = Provider();
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = "/oauth2/token", Reply = "503" });

        var (written, _) = await ServeHttp1Async(TokenRequest(), provider, new AnonymousAuthenticationPolicy(), faults: plan);

        StringAssert.StartsWith(written, "HTTP/1.1 503 ");
        Assert.DoesNotContain("access_token", written, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_ARequestToAnUnclaimedPath_IsServedFromTheContentStore()
    {
        var (provider, _, _) = Provider();

        var (written, _) = await ServeHttp1Async(Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n"), provider, new AnonymousAuthenticationPolicy());

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
        StringAssert.EndsWith(written, FileBody);
    }

    [TestMethod]
    public async Task ServeAsync_BearerLoginWithAnIssuedToken_ServesTheFileAndPublishesALoginJudgedEvent()
    {
        var (provider, tokens, _) = Provider();
        tokens.Seed(KnownToken, "app", "app", null, 3600);
        var events = new RecordingSurlEventPublisher();

        var (written, _) = await ServeHttp1Async(FileRequest(KnownToken), provider, LoginPolicy(), events: events);

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
        StringAssert.EndsWith(written, FileBody);
        var login = events.Events.OfType<LoginJudgedEvent>().Single();
        Assert.AreEqual("bearer-oauth2", login.Mechanism);
        Assert.AreEqual("app", login.Account);
        Assert.AreEqual("http", login.Scheme);
        Assert.IsTrue(login.IsAccepted);
        Assert.IsFalse(login.IsRefusedByFault);
        Assert.DoesNotContain(KnownToken, string.Join("\n", events.Events.Select(surlEvent => surlEvent.ToString())), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_BearerLoginAfterTheTokenExpired_IsRefusedWithAnInvalidTokenChallenge()
    {
        var (provider, tokens, clock) = Provider();
        tokens.Seed(KnownToken, "app", "app", null, 60);
        clock.Advance(TimeSpan.FromSeconds(60));

        var (written, _) = await ServeHttp1Async(FileRequest(KnownToken), provider, LoginPolicy(), clock: clock);

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "WWW-Authenticate: Bearer realm=\"surl\", error=\"invalid_token\"\r\n");
        Assert.DoesNotContain("Hello from Surl", written, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_BearerLoginWithATokenTheBookNeverIssued_IsRefusedAsAnyBadBearerTokenIs()
    {
        var (provider, _, _) = Provider();

        var (written, events) = await ServeHttp1Async(FileRequest("never-issued"), provider, LoginPolicy());

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "WWW-Authenticate: " + BearerChallenge + "\r\n");
        Assert.IsEmpty(events.Events.OfType<LoginJudgedEvent>());
    }

    [TestMethod]
    public async Task ServeAsync_ABadBearerTokenOnAServerThatNeedsNoLogin_IsServedAsBefore()
    {
        var (provider, tokens, clock) = Provider();
        tokens.Seed(KnownToken, "app", "app", null, 60);
        clock.Advance(TimeSpan.FromSeconds(60));

        var (written, _) = await ServeHttp1Async(FileRequest(KnownToken), provider, new AnonymousAuthenticationPolicy(), clock: clock);

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ServeAsync_RefuseLoginFaultOnALiveToken_RefusesTheLoginAndPublishesIt()
    {
        var (provider, tokens, _) = Provider();
        tokens.Seed(KnownToken, "app", "app", null, 3600);
        var events = new RecordingSurlEventPublisher();
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.RefuseLogin) { Account = "app" });

        var (written, _) = await ServeHttp1Async(FileRequest(KnownToken), provider, LoginPolicy(), events: events, faults: plan);

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "WWW-Authenticate: " + BearerChallenge + "\r\n");
        var login = events.Events.OfType<LoginJudgedEvent>().Single();
        Assert.IsFalse(login.IsAccepted);
        Assert.IsTrue(login.IsRefusedByFault);
        Assert.HasCount(1, events.Events.OfType<FaultAppliedEvent>());
    }

    [TestMethod]
    public async Task ServeAsync_ChosenUnauthorizedErrorAfterABearerLogin_OffersThePolicysChallenges()
    {
        var (provider, tokens, _) = Provider();
        tokens.Seed(KnownToken, "app", "app", null, 3600);
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = "/file.txt", Reply = "401" });

        var (written, _) = await ServeHttp1Async(FileRequest(KnownToken), provider, LoginPolicy(), faults: plan);

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
        StringAssert.Contains(written, "WWW-Authenticate: " + BearerChallenge + "\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_NonBearerAuthorization_IsJudgedByThePolicyAlone()
    {
        var (provider, _, _) = Provider();
        var request = Ascii($"GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: {BasicClient}\r\n\r\n");

        var (written, _) = await ServeHttp1Async(request, provider, LoginPolicy());

        StringAssert.StartsWith(written, "HTTP/1.1 401 ");
    }

    [TestMethod]
    public async Task ServeAsync_BearerTokenTheStoreAccountHolds_StillLogsInThroughThePolicy()
    {
        var (provider, _, _) = Provider();

        var (written, _) = await ServeHttp1Async(FileRequest("policy-token"), provider, LoginPolicy(acceptedToken: "policy-token"));

        StringAssert.StartsWith(written, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ServeAsync_WithNoProvider_EveryAnswerIsByteForByteAsBefore()
    {
        var request = TokenRequest();
        var plain = new InMemoryConnection(RecordedFixture.Whole(request));
        var withNone = new InMemoryConnection(RecordedFixture.Whole(request));

        await Server(null, new AnonymousAuthenticationPolicy()).ServeAsync(plain, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));
        await Server(null, new AnonymousAuthenticationPolicy()).ServeAsync(withNone, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        CollectionAssert.AreEqual(plain.WrittenBytes, withNone.WrittenBytes);
        Assert.DoesNotContain("access_token", Latin1(plain.WrittenBytes), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ServeAsync_Http2TokenRequest_IsAnsweredFromTheProvider()
    {
        var (provider, _, _) = Provider();
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(
            Http2TestClient.Start(),
            client.Headers(1, Http2TestClient.RequestFields("POST", "/oauth2/token", ("authorization", BasicClient), ("content-type", "application/x-www-form-urlencoded"), ("content-length", TokenBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))), endStream: false),
            Http2TestClient.Data(1, TokenBody, endStream: true));
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));

        await Server(provider, new AnonymousAuthenticationPolicy()).ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        StringAssert.Contains(response.BodyText, "\"token_type\":\"Bearer\"");
    }

    [TestMethod]
    public async Task ServeAsync_Http2BearerLogin_ServesTheFile()
    {
        var (provider, tokens, _) = Provider();
        tokens.Seed(KnownToken, "app", "app", null, 3600);
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Start(), client.Get(1, "/file.txt", true, ("authorization", "Bearer " + KnownToken)));
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));

        await Server(provider, LoginPolicy()).ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual(FileBody, response.BodyText);
    }

    [TestMethod]
    public async Task ServeAsync_Http3TokenRequest_IsAnsweredFromTheProvider()
    {
        var (provider, _, _) = Provider();
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), OpenIdProvider = provider };
        await client.StartAsync(TestContext.CancellationToken);

        client.Send(0, [.. client.Request("POST", "/oauth2/token", ("authorization", BasicClient), ("content-type", "application/x-www-form-urlencoded")), .. Http3TestClient.Frame(Http3FrameType.Data, Ascii(TokenBody))], fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        StringAssert.Contains(response.BodyText, "\"token_type\":\"Bearer\"");
    }

    [TestMethod]
    public async Task ServeAsync_Http3BearerLogin_ServesTheFileAndPublishesALoginJudgedEvent()
    {
        var (provider, tokens, _) = Provider();
        tokens.Seed(KnownToken, "app", "app", null, 3600);
        var events = new RecordingSurlEventPublisher();
        using var client = new Http3TestClient { ProtocolServerPolicy = LoginPolicy(), OpenIdProvider = provider, Events = events };
        await client.StartAsync(TestContext.CancellationToken);

        client.Send(0, client.Request("GET", "/file.txt", ("authorization", "Bearer " + KnownToken)), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual(FileBody, response.BodyText);
        Assert.AreEqual("bearer-oauth2", events.Events.OfType<LoginJudgedEvent>().Single().Mechanism);
    }

    private static (OpenIdProviderHost Provider, OAuth2TokenBook Tokens, ManualTimeProvider Clock) Provider()
    {
        var clock = new ManualTimeProvider(Now);
        var clients = new OAuth2ClientBook();
        clients.Add("app", "s3cret");
        var tokens = new OAuth2TokenBook(clock, new CryptographicProviderRandom());

        return (new OpenIdProviderHost(new ClientCredentialsTokenEndpoint(clients, tokens, 3600), tokens), tokens, clock);
    }

    // A policy that logs a request in only with the one token it accepts, and otherwise challenges with Bearer.
    private static UnitTestAuthenticationPolicy LoginPolicy(string? acceptedToken = null) =>
        new(request => request.Fields.Any(field => field.Key == "Authorization" && acceptedToken is not null && field.Value == "Bearer " + acceptedToken)
            ? new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], "policy-account")
            : new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BearerChallenge], null))
        {
            OfferedChallenges = [BearerChallenge],
        };

    private static byte[] TokenRequest(string? authorization = null) => Ascii(
        $"POST /oauth2/token HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: {authorization ?? BasicClient}\r\n"
        + $"Content-Type: application/x-www-form-urlencoded\r\nContent-Length: {TokenBody.Length}\r\n\r\n{TokenBody}");

    private static byte[] FileRequest(string token) =>
        Ascii($"GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: Bearer {token}\r\n\r\n");

    private static HttpProtocolServer Server(OpenIdProviderHost? provider, IAuthenticationPolicy policy) =>
        new(new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), policy, false, [])
        {
            OpenIdProvider = provider,
        };

    private async Task<(string Written, RecordingSurlEventPublisher Events)> ServeHttp1Async(
        byte[] request, OpenIdProviderHost provider, IAuthenticationPolicy policy, RecordingSurlEventPublisher? events = null, IFaultPlan? faults = null, ManualTimeProvider? clock = null)
    {
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));
        events ??= new RecordingSurlEventPublisher();
        var context = Context(new RecordingExchangeLog(), clock ?? new ManualTimeProvider(Now), TestContext.CancellationToken) with
        {
            Events = events,
            Faults = faults ?? EmptyFaultPlan.Instance,
        };

        await Server(provider, policy).ServeAsync(connection, context);

        return (Latin1(connection.WrittenBytes), events);
    }
}
