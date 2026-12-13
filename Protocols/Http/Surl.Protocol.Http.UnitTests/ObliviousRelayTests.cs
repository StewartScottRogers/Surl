using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The Oblivious HTTP relay (ADR-0215 decision 4; RFC 9458 section 6.2): what it forwards, what it never forwards, and its own errors.</summary>
[TestClass]
public sealed class ObliviousRelayTests
{
    private const string RelayPath = "/relay";

    private const string GatewayHost = "gateway.test";

    private const int GatewayPort = 8081;

    private const string RequestType = "message/ohttp-req";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private sealed class Rig
    {
        public required ObliviousRelayHandler Handler { get; init; }

        public required InMemoryOriginConnector Connector { get; init; }

        public required RecordingExchangeLog Log { get; init; }

        public required ManualTimeProvider Time { get; init; }

        public required ObliviousRelayEndpoint Relay { get; init; }
    }

    private Rig NewRig(ScriptedFaultPlan? plan = null, int gatewayPort = GatewayPort, string gatewayHost = GatewayHost)
    {
        var connector = new InMemoryOriginConnector();
        var relay = new ObliviousRelayEndpoint(RelayPath, gatewayHost, gatewayPort, "/gateway", connector);
        var log = new RecordingExchangeLog();
        var time = new ManualTimeProvider(Now);
        var context = Context(log, time, Token);
        if (plan is not null)
        {
            context = context with { Faults = plan };
        }

        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var answerer = new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null));

        return new Rig { Handler = new ObliviousRelayHandler(answerer, answerer, [relay]), Connector = connector, Log = log, Time = time, Relay = relay };
    }

    private sealed class RelayBody(byte[] bytes, long? announced = null, bool isReadable = true, HttpRequestBodyDiscardOutcome outcome = HttpRequestBodyDiscardOutcome.Discarded, bool isAnnounced = true) : IHttpRequestBody
    {
        public bool IsAnnounced => isAnnounced;

        public long? AnnouncedLength => announced ?? bytes.Length;

        public bool IsReadable => isReadable;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            Task.FromResult(HttpRequestBodyDiscardOutcome.Discarded);

        public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
        {
            await destination.WriteAsync(bytes, cancellationToken);

            return outcome;
        }
    }

    private static HttpRequest Post(byte[] body, string method = "POST", string? contentType = RequestType, IHttpRequestBody? requestBody = null, params KeyValuePair<string, string>[] more) =>
        new(method, RelayPath, "relay.test", [.. (contentType is null ? [] : new[] { new KeyValuePair<string, string>("Content-Type", contentType) }), .. more], requestBody ?? new RelayBody(body));

    private static InMemoryConnection Gateway(string reply, bool peerHalfCloses = true) =>
        new([Encoding.Latin1.GetBytes(reply)], peerHalfClosesWhenExhausted: peerHalfCloses);

    private static string TextOf(HttpAnswer answer) => Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);

    private static string FieldOf(HttpAnswer answer, string name) => answer.Fields.Single(field => field.Key == name).Value;

    private const string OkReply = "HTTP/1.1 200 OK\r\nContent-Type: message/ohttp-res\r\nContent-Length: 5\r\nServer: gw\r\nVia: 1.1 gw\r\nSet-Cookie: a=b\r\nConnection: close\r\n\r\nÿ\u0000abc";

    [TestMethod]
    public async Task AnswerAsync_SealedPost_ReachesTheGatewayWithOnlyTheFieldsTheAdrLetsPassAndComesBackAsTheGatewayGaveIt()
    {
        var rig = NewRig();
        var gateway = Gateway(OkReply);
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, gateway);
        byte[] sealedRequest = [1, 2, 3, 0, 255];

        var answer = await rig.Handler.AnswerAsync(Post(sealedRequest), Token);

        var expected = Encoding.ASCII.GetBytes($"POST /gateway HTTP/1.1\r\nHost: {GatewayHost}:{GatewayPort}\r\nContent-Type: message/ohttp-req\r\nContent-Length: 5\r\nConnection: close\r\nAccept: message/ohttp-res\r\n\r\n").Concat(sealedRequest).ToArray();
        CollectionAssert.AreEqual(expected, gateway.WrittenBytes);
        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("message/ohttp-res", FieldOf(answer, "Content-Type"));
        Assert.AreEqual("5", FieldOf(answer, "Content-Length"));
        CollectionAssert.AreEqual(new byte[] { 0xff, 0, (byte)'a', (byte)'b', (byte)'c' }, ((HttpAnswerBody.Bytes)answer.Body).Content.ToArray());
        Assert.IsFalse(answer.Fields.Any(field => field.Key is "Via" or "Set-Cookie"));
        Assert.AreEqual(10, rig.Connector.Requests.Single().Timeout.TotalSeconds);
    }

    [TestMethod]
    public async Task AnswerAsync_ClientFields_NeverReachTheGateway()
    {
        var rig = NewRig(gatewayPort: 80, gatewayHost: "::1");
        var gateway = Gateway(OkReply);
        rig.Connector.ScriptConnection("::1", 80, gateway);
        var request = Post(
            [9],
            requestBody: null,
            more:
            [
                new("Cookie", "session=secret"),
                new("Authorization", "Bearer secret"),
                new("Forwarded", "for=10.9.8.7"),
                new("X-Forwarded-For", "10.9.8.7"),
                new("Via", "1.1 proxy"),
                new("User-Agent", "curl/8"),
                new("Referer", "http://r.test/"),
                new("Origin", "http://o.test"),
            ]);

        await rig.Handler.AnswerAsync(request, Token);

        var sent = Encoding.Latin1.GetString(gateway.WrittenBytes);
        StringAssert.Contains(sent, "Host: [::1]\r\n");
        foreach (var leaked in new[] { "Cookie", "secret", "Forwarded", "10.9.8.7", "Via", "User-Agent", "curl", "Referer", "Origin", "relay.test", "50000" })
        {
            Assert.DoesNotContain(leaked, sent, StringComparison.Ordinal, leaked);
        }
    }

    [TestMethod]
    [DataRow(OriginConnectionFailure.Refused)]
    [DataRow(OriginConnectionFailure.HostNotFound)]
    [DataRow(OriginConnectionFailure.NotAllowed)]
    [DataRow(OriginConnectionFailure.Unreachable)]
    public async Task AnswerAsync_GatewayThatCannotBeReached_Is502BadGatewayWithoutTheAddress(OriginConnectionFailure failure)
    {
        var rig = NewRig();
        rig.Connector.ScriptFailure(GatewayHost, GatewayPort, failure);

        var answer = await rig.Handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual(502, answer.Status.Code);
        Assert.AreEqual("bad gateway", TextOf(answer));
        Assert.IsFalse(rig.Log.Notes.Any(note => note.Contains("502", StringComparison.Ordinal) && !note.Contains("the gateway", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task AnswerAsync_ConnectionThatTimesOut_Is504GatewayTimeout()
    {
        var rig = NewRig();
        rig.Connector.ScriptFailure(GatewayHost, GatewayPort, OriginConnectionFailure.TimedOut);

        var answer = await rig.Handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual(504, answer.Status.Code);
        Assert.AreEqual("gateway timeout", TextOf(answer));
        Assert.AreEqual("no-store", FieldOf(answer, "Cache-Control"));
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task AnswerAsync_GatewayThatNeverAnswers_Is504WhenTheTimeRunsOut()
    {
        var rig = NewRig();
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, Gateway(string.Empty, peerHalfCloses: false));

        var pending = rig.Handler.AnswerAsync(Post([1]), Token);
        while (rig.Time.ActiveTimerCount == 0)
        {
            await Task.Delay(1, Token);
        }

        rig.Time.Advance(rig.Relay.GatewayTimeout + TimeSpan.FromSeconds(1));
        var answer = await pending;

        Assert.AreEqual(504, answer.Status.Code);
        Assert.AreEqual("gateway timeout", TextOf(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_CallerThatCancels_IsNotAGatewayTimeout()
    {
        var rig = NewRig();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Handler.AnswerAsync(Post([1]), cancelled.Token));
    }

    [TestMethod]
    public async Task AnswerAsync_BodyPastOneMebibyte_Is413WhetherAnnouncedOrNot()
    {
        var rig = NewRig();
        var announced = await rig.Handler.AnswerAsync(Post([], requestBody: new RelayBody([], announced: (1 << 20) + 1)), Token);
        var streamed = await rig.Handler.AnswerAsync(Post([], requestBody: new RelayBody(new byte[(1 << 20) + 1], announced: 10)), Token);

        Assert.AreEqual(413, announced.Status.Code);
        Assert.AreEqual(413, streamed.Status.Code);
        Assert.IsEmpty(rig.Connector.Requests);
    }

    [TestMethod]
    public async Task AnswerAsync_BodyOfExactlyOneMebibyte_IsForwarded()
    {
        var rig = NewRig();
        var gateway = Gateway(OkReply);
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, gateway);

        var answer = await rig.Handler.AnswerAsync(Post(new byte[1 << 20]), Token);

        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    [DataRow("application/json")]
    [DataRow(null)]
    public async Task AnswerAsync_OtherMediaType_Is415(string? contentType)
    {
        var rig = NewRig();

        var answer = await rig.Handler.AnswerAsync(Post([1], contentType: contentType), Token);

        Assert.AreEqual(415, answer.Status.Code);
        Assert.IsEmpty(rig.Connector.Requests);
    }

    [TestMethod]
    public async Task AnswerAsync_MediaTypeWithParametersAndOtherCase_IsAccepted()
    {
        var rig = NewRig();
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, Gateway(OkReply));

        var answer = await rig.Handler.AnswerAsync(Post([1], contentType: "Message/OHTTP-Req; x=y"), Token);

        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_OtherMethod_Is405WithAllowPost()
    {
        var rig = NewRig();

        var answer = await rig.Handler.AnswerAsync(Post([], method: "GET"), Token);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.AreEqual("POST", FieldOf(answer, "Allow"));
    }

    [TestMethod]
    public async Task AnswerAsync_BodyTheServerCannotRead_Is400()
    {
        var rig = NewRig();
        var unreadable = await rig.Handler.AnswerAsync(Post([1], requestBody: new RelayBody([1], isReadable: false)), Token);
        var malformed = await rig.Handler.AnswerAsync(Post([1], requestBody: new RelayBody([1], outcome: HttpRequestBodyDiscardOutcome.Incomplete)), Token);

        Assert.AreEqual(400, unreadable.Status.Code);
        Assert.AreEqual(400, malformed.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PostWithNoBody_ForwardsAnEmptyBody()
    {
        var rig = NewRig();
        var gateway = Gateway(OkReply);
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, gateway);

        await rig.Handler.AnswerAsync(Post([], requestBody: new RelayBody([], isAnnounced: false)), Token);

        StringAssert.Contains(Encoding.ASCII.GetString(gateway.WrittenBytes), "Content-Length: 0\r\n");
    }

    [TestMethod]
    public async Task AnswerAsync_GatewayAnswerThatIsNot200_IsReturnedWithItsStatusMediaTypeAndBody()
    {
        var rig = NewRig();
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, Gateway("HTTP/1.1 422 Unprocessable Content\r\nContent-Type: application/problem+json\r\nContent-Length: 2\r\nX-Other: 1\r\n\r\n{}"));
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, Gateway("HTTP/1.1 503 Service Unavailable\r\nContent-Length: 0\r\n\r\n"));

        var problem = await rig.Handler.AnswerAsync(Post([1]), Token);
        var bare = await rig.Handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual(422, problem.Status.Code);
        Assert.AreEqual("application/problem+json", FieldOf(problem, "Content-Type"));
        Assert.AreEqual("{}", TextOf(problem));
        Assert.IsFalse(problem.Fields.Any(field => field.Key == "X-Other"));
        Assert.AreEqual(503, bare.Status.Code);
        Assert.IsFalse(bare.Fields.Any(field => field.Key == "Content-Type"));
    }

    [TestMethod]
    public async Task AnswerAsync_ChunkedGatewayAnswer_IsReturnedWhole()
    {
        var rig = NewRig();
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, Gateway("HTTP/1.1 200 OK\r\nContent-Type: message/ohttp-res\r\nTransfer-Encoding: chunked\r\n\r\n3\r\nabc\r\n2\r\nde\r\n0\r\n\r\n"));

        var answer = await rig.Handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual("abcde", TextOf(answer));
        Assert.AreEqual("5", FieldOf(answer, "Content-Length"));
    }

    [TestMethod]
    public async Task AnswerAsync_GatewayAnswerEndedByTheClose_IsReturnedWhole()
    {
        var rig = NewRig();
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, Gateway("HTTP/1.1 200 OK\r\nContent-Type: message/ohttp-res\r\nConnection: close\r\n\r\nabcde"));

        var answer = await rig.Handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual("abcde", TextOf(answer));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("HTTP/1.1 200 OK\r\nContent-Le")]
    [DataRow("HTTP/1.1 200 OK\r\nContent-Length: 9\r\n\r\nabc")]
    public async Task AnswerAsync_GatewayThatClosesBeforeAWholeAnswer_Is502(string reply)
    {
        var rig = NewRig();
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, Gateway(reply));

        var answer = await rig.Handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual(502, answer.Status.Code);
        Assert.AreEqual("bad gateway", TextOf(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_GatewayAnswerPastTheLimit_Is502()
    {
        var rig = NewRig();
        var huge = "HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n" + new string('a', (1 << 20) + (64 * 1024) + 100);
        rig.Connector.ScriptConnection(GatewayHost, GatewayPort, Gateway(huge, peerHalfCloses: false));

        var answer = await rig.Handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual(502, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_OtherPath_GoesToTheInnerHandler()
    {
        var rig = NewRig();
        var request = new HttpRequest("GET", "/missing.txt", "x", [], new RelayBody([], isAnnounced: false));

        var answer = await rig.Handler.AnswerAsync(request, Token);

        Assert.AreEqual(404, answer.Status.Code);
        Assert.IsEmpty(rig.Connector.Requests);
    }

    [TestMethod]
    public async Task AnswerAsync_FaultRuleForTheRelayPath_AnswersBeforeForwarding()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = RelayPath, Reply = "503" });
        var rig = NewRig(plan: plan);

        var answer = await rig.Handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual(503, answer.Status.Code);
        Assert.IsEmpty(rig.Connector.Requests);
    }

    private (ObliviousRelayHandler Handler, InMemoryOriginTlsConnector Connector, ObliviousRelayEndpoint Relay) NewHttpsRig(int port = 443, bool verifyCertificate = true)
    {
        var connector = new InMemoryOriginTlsConnector();
        var relay = new ObliviousRelayEndpoint(RelayPath, GatewayHost, port, "/gateway", connector, verifyCertificate);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token);
        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var answerer = new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null));

        return (new ObliviousRelayHandler(answerer, answerer, [relay]), connector, relay);
    }

    [TestMethod]
    public async Task AnswerAsync_HttpsGateway_ForwardsOverTlsVerifyingTheCertificateAndReturnsTheAnswerByteForByte()
    {
        var (handler, connector, relay) = NewHttpsRig();
        var gateway = Gateway(OkReply);
        connector.ScriptConnection(GatewayHost, 443, gateway);
        byte[] sealedRequest = [1, 2, 3, 0, 255];

        var answer = await handler.AnswerAsync(Post(sealedRequest), Token);

        var expected = Encoding.ASCII.GetBytes($"POST /gateway HTTP/1.1\r\nHost: {GatewayHost}\r\nContent-Type: message/ohttp-req\r\nContent-Length: 5\r\nConnection: close\r\nAccept: message/ohttp-res\r\n\r\n").Concat(sealedRequest).ToArray();
        CollectionAssert.AreEqual(expected, gateway.WrittenBytes);
        CollectionAssert.AreEqual(new byte[] { 0xff, 0, (byte)'a', (byte)'b', (byte)'c' }, ((HttpAnswerBody.Bytes)answer.Body).Content.ToArray());
        Assert.AreEqual("message/ohttp-res", FieldOf(answer, "Content-Type"));
        var request = connector.Requests.Single();
        Assert.AreEqual(GatewayHost, request.ServerName);
        Assert.IsTrue(request.VerifyCertificate);
        Assert.IsTrue(relay.IsGatewaySecure);
    }

    [TestMethod]
    public async Task AnswerAsync_HttpsGatewayOnAnotherPort_NamesThePortInHostAndCanSkipVerificationOnlyWhenAsked()
    {
        var (handler, connector, _) = NewHttpsRig(port: 8443, verifyCertificate: false);
        var gateway = Gateway(OkReply);
        connector.ScriptConnection(GatewayHost, 8443, gateway);

        await handler.AnswerAsync(Post([1]), Token);

        StringAssert.Contains(Encoding.Latin1.GetString(gateway.WrittenBytes), $"Host: {GatewayHost}:8443\r\n");
        Assert.IsFalse(connector.Requests.Single().VerifyCertificate);
    }

    [TestMethod]
    [DataRow(OriginConnectionFailure.TlsHandshakeFailed)]
    [DataRow(OriginConnectionFailure.Refused)]
    public async Task AnswerAsync_HttpsGatewayWhoseCertificateOrConnectionFails_Is502BadGateway(OriginConnectionFailure failure)
    {
        var (handler, connector, _) = NewHttpsRig();
        connector.ScriptFailure(GatewayHost, 443, failure);

        var answer = await handler.AnswerAsync(Post([1]), Token);

        Assert.AreEqual(502, answer.Status.Code);
        Assert.AreEqual("bad gateway", TextOf(answer));
    }

    [TestMethod]
    public void Endpoint_PlainGateway_IsNotSecure()
    {
        Assert.IsFalse(new ObliviousRelayEndpoint("/r", "h", 1, "/g", new InMemoryOriginConnector()).IsGatewaySecure);
    }

    [TestMethod]
    public void Endpoint_BadArguments_AreRefused()
    {
        var connector = new InMemoryOriginConnector();

        Assert.Throws<ArgumentNullException>(() => new ObliviousRelayEndpoint(null!, "h", 1, "/g", connector));
        Assert.Throws<ArgumentNullException>(() => new ObliviousRelayEndpoint("/r", "h", 1, null!, connector));
        Assert.Throws<ArgumentNullException>(() => new ObliviousRelayEndpoint("/r", "h", 1, "/g", (IOriginConnector)null!));
        Assert.Throws<ArgumentNullException>(() => new ObliviousRelayEndpoint("/r", "h", 1, "/g", (IOriginTlsConnector)null!));
        Assert.Throws<ArgumentException>(() => new ObliviousRelayEndpoint("/r", string.Empty, 1, "/g", connector));
        Assert.Throws<ArgumentException>(() => new ObliviousRelayEndpoint("r", "h", 1, "/g", connector));
        Assert.Throws<ArgumentException>(() => new ObliviousRelayEndpoint("/r", "h", 1, "/g?x", connector));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ObliviousRelayEndpoint("/r", "h", 0, "/g", connector));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ObliviousRelayEndpoint("/r", "h", 65536, "/g", connector));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ObliviousRelayEndpoint("/r", "h", 1, "/g", connector, TimeSpan.Zero));
        var made = new ObliviousRelayEndpoint("/r", "h", 65535, "/g", connector, TimeSpan.FromSeconds(3));
        Assert.AreEqual("/r", made.RelayPath);
        Assert.AreEqual("h", made.GatewayHost);
        Assert.AreEqual(65535, made.GatewayPort);
        Assert.AreEqual("/g", made.GatewayPath);
        Assert.AreEqual(TimeSpan.FromSeconds(3), made.GatewayTimeout);
        Assert.AreEqual(ObliviousRelayEndpoint.DefaultGatewayTimeout, new ObliviousRelayEndpoint("/r", "h", 1, "/g", connector).GatewayTimeout);
    }

    [TestMethod]
    public async Task ServeAsync_Http11WithARelay_ForwardsTheSealedPostAndAnswersTheGatewaysAnswer()
    {
        var connector = new InMemoryOriginConnector();
        var gateway = Gateway(OkReply);
        connector.ScriptConnection(GatewayHost, GatewayPort, gateway);
        var relay = new ObliviousRelayEndpoint(RelayPath, GatewayHost, GatewayPort, "/gateway", connector);
        var server = new HttpProtocolServer(new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy()) { ObliviousRelays = [relay] };
        var connection = new InMemoryConnection([Ascii($"POST {RelayPath} HTTP/1.1\r\nHost: x\r\nContent-Type: message/ohttp-req\r\nContent-Length: 3\r\nCookie: a=b\r\nConnection: close\r\n\r\nabc")]);

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token));

        var text = Latin1(connection.WrittenBytes);
        StringAssert.StartsWith(text, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(text, "Content-Type: message/ohttp-res\r\n");
        StringAssert.EndsWith(text, "ÿ\u0000abc");
        Assert.DoesNotContain("Cookie", Latin1(gateway.WrittenBytes), StringComparison.Ordinal);
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task Http3ProtocolServer_WithARelay_ForwardsTheSealedPostAndAnswersTheGatewaysAnswer()
    {
        var connector = new InMemoryOriginConnector();
        var gateway = Gateway(OkReply);
        connector.ScriptConnection(GatewayHost, GatewayPort, gateway);
        var relay = new ObliviousRelayEndpoint(RelayPath, GatewayHost, GatewayPort, "/gateway", connector);
        using var h3 = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), ObliviousRelays = [relay] };
        await h3.StartAsync(Token);

        h3.Send(0, [.. h3.Request("POST", RelayPath, ("content-type", RequestType), ("cookie", "a=b")), .. Http3TestClient.Frame(Http3FrameType.Data, [1, 2, 3])], fin: true);
        await h3.UntilAsync(() => h3.HasEnded(0), Token);

        var answer = h3.Response(0);
        Assert.AreEqual("200", answer.Status);
        Assert.AreEqual("message/ohttp-res", answer.Fields.Single(field => field.Name == "content-type").Value);
        CollectionAssert.AreEqual(System.Text.Encoding.Latin1.GetBytes("ÿ\u0000abc"), System.Text.Encoding.Latin1.GetBytes(answer.BodyText));
        var forwarded = Latin1(gateway.WrittenBytes);
        StringAssert.StartsWith(forwarded, "POST /gateway HTTP/1.1\r\n");
        StringAssert.Contains(forwarded, "Accept: message/ohttp-res\r\n");
        Assert.DoesNotContain("Via", forwarded, StringComparison.Ordinal);
        Assert.DoesNotContain("Forwarded", forwarded, StringComparison.Ordinal);
        Assert.DoesNotContain("Cookie", Latin1(gateway.WrittenBytes), StringComparison.Ordinal);
    }
}
