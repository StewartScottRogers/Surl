using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.Cryptography.Hpke;
using Surl.ObliviousHttp;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The Oblivious HTTP gateway (ADR-0215 decision 3; RFC 9458): key configuration, the sealed request answered by the instance, and every refusal before the seal.</summary>
[TestClass]
public sealed class ObliviousGatewayTests
{
    private const string GatewayPath = "/gateway";

    private const string RequestType = "message/ohttp-req";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static ObliviousGatewayEndpoint NewEndpoint() =>
        new(OhttpGatewayKey.Create(1, new SeededOhttpRandom(42)), new SeededOhttpRandom(43), GatewayPath);

    private sealed class Rig
    {
        public required ObliviousGatewayEndpoint Endpoint { get; init; }

        public required ObliviousGatewayTestClient Client { get; init; }

        public required ObliviousGatewayHandler Handler { get; init; }

        public required RecordingSurlEventPublisher Events { get; init; }

        public required RecordingExchangeLog Log { get; init; }

        public required ExchangeContext Context { get; init; }
    }

    private Rig NewRig(ScriptedHttpResponses? routes = null, IAuthenticationPolicy? policy = null, ScriptedFaultPlan? plan = null, Func<HttpRequestAnswerer, IHttpRequestHandler>? chain = null)
    {
        var endpoint = NewEndpoint();
        var events = new RecordingSurlEventPublisher();
        var log = new RecordingExchangeLog();
        var context = Context(log, new FixedTimeProvider(Now), Token) with { Events = events };
        if (plan is not null)
        {
            context = context with { Faults = plan };
        }

        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var answerer = new HttpRequestAnswerer(context, store, (policy ?? new AnonymousAuthenticationPolicy()).StartHttpConnection(null), scriptedResponses: routes);

        return new Rig
        {
            Endpoint = endpoint,
            Client = new ObliviousGatewayTestClient(endpoint.Key),
            Handler = new ObliviousGatewayHandler(chain is null ? answerer : chain(answerer), answerer, endpoint),
            Events = events,
            Log = log,
            Context = context,
        };
    }

    private sealed class GatewayBody(byte[] bytes, long? announced = null, bool isReadable = true, HttpRequestBodyDiscardOutcome outcome = HttpRequestBodyDiscardOutcome.Discarded, bool isAnnounced = true) : IHttpRequestBody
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

    private static HttpRequest Post(byte[] body, string path = GatewayPath, string? contentType = RequestType, IHttpRequestBody? requestBody = null) =>
        new("POST", path, "example.test", contentType is null ? [] : [new("Content-Type", contentType)], requestBody ?? new GatewayBody(body));

    private static HttpRequest Plain(string method, string path) =>
        new(method, path, "example.test", [], new GatewayBody([], isAnnounced: false));

    private static byte[] BodyOf(HttpAnswer answer) => ((HttpAnswerBody.Bytes)answer.Body).Content.ToArray();

    private static string FieldOf(HttpAnswer answer, string name) => answer.Fields.Single(field => field.Key == name).Value;

    private async Task<(HttpAnswer Outer, (int Status, List<BinaryHttpField> Fields, byte[] Content) Inner)> ExchangeAsync(Rig rig, BinaryHttpRequest inner, HpkeAead aead = HpkeAead.Aes128Gcm, string path = GatewayPath)
    {
        var sealedRequest = rig.Client.Seal(inner, aead);
        var outer = await rig.Handler.AnswerAsync(Post(sealedRequest.Message, path), Token);

        Assert.AreEqual(200, outer.Status.Code);
        Assert.AreEqual("message/ohttp-res", FieldOf(outer, "Content-Type"));

        return (outer, ObliviousGatewayTestClient.Open(sealedRequest, BodyOf(outer)));
    }

    [TestMethod]
    [DataRow(GatewayPath)]
    [DataRow("/.well-known/ohttp-gateway")]
    public async Task AnswerAsync_GetOfAGatewayPath_IsTheKeyConfigurationAsApplicationOhttpKeys(string path)
    {
        var rig = NewRig();

        var answer = await rig.Handler.AnswerAsync(Plain("GET", path), Token);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("application/ohttp-keys", FieldOf(answer, "Content-Type"));
        CollectionAssert.AreEqual(rig.Endpoint.Key.WriteKeyCollection(), BodyOf(answer));
        Assert.AreEqual(BodyOf(answer).Length.ToString(System.Globalization.CultureInfo.InvariantCulture), FieldOf(answer, "Content-Length"));
        Assert.IsTrue(OhttpKeyConfigurationCodec.TryReadCollection(BodyOf(answer), out var configurations));
        var configuration = Assert.ContainsSingle(configurations);
        Assert.AreEqual(rig.Endpoint.Key.KeyId, configuration.KeyId);
        CollectionAssert.AreEqual(rig.Endpoint.Key.PublicKey, configuration.PublicKey);
        Assert.HasCount(2, configuration.Suites);
    }

    [TestMethod]
    public async Task AnswerAsync_HeadOfTheGatewayPath_HasTheHeadOfAGetAndNoBody()
    {
        var rig = NewRig();

        var answer = await rig.Handler.AnswerAsync(Plain("HEAD", GatewayPath), Token);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
        Assert.AreEqual(rig.Endpoint.Key.WriteKeyCollection().Length.ToString(System.Globalization.CultureInfo.InvariantCulture), FieldOf(answer, "Content-Length"));
    }

    [TestMethod]
    public async Task AnswerAsync_OtherMethodOnTheGatewayPath_Is405WithAllowGetHeadPost()
    {
        var answer = await NewRig().Handler.AnswerAsync(Plain("DELETE", GatewayPath), Token);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.AreEqual("GET, HEAD, POST", FieldOf(answer, "Allow"));
    }

    [TestMethod]
    public async Task AnswerAsync_AnotherPath_IsLeftToTheInnerHandler()
    {
        var answer = await NewRig().Handler.AnswerAsync(Plain("GET", "/file.txt"), Token);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(answer.Body);
    }

    [TestMethod]
    [DataRow(HpkeAead.Aes128Gcm)]
    [DataRow(HpkeAead.ChaCha20Poly1305)]
    public async Task AnswerAsync_AnEncapsulatedGetOfAFile_IsAnEncapsulated200HoldingTheFile(HpkeAead aead)
    {
        var rig = NewRig();

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/file.txt"), aead);

        Assert.AreEqual(200, inner.Status);
        Assert.AreEqual(FileBody, Encoding.ASCII.GetString(inner.Content));
        Assert.IsTrue(inner.Fields.Any(field => field.Name == "content-length" && field.Value == FileBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.IsFalse(inner.Fields.Any(field => field.Name != field.Name.ToLowerInvariant()));
    }

    [TestMethod]
    public async Task AnswerAsync_AnEncapsulatedHeadOfAFile_HasNoContent()
    {
        var rig = NewRig();

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/file.txt") with { Method = "HEAD" });

        Assert.AreEqual(200, inner.Status);
        Assert.IsEmpty(inner.Content);
    }

    [TestMethod]
    public async Task AnswerAsync_AnEncapsulatedRangeRequest_IsTheMultipartBodyOfBothRanges()
    {
        var rig = NewRig();

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/file.txt", "example.test", new BinaryHttpField("range", "bytes=0-1,3-4")));

        Assert.AreEqual(206, inner.Status);
        var text = Encoding.ASCII.GetString(inner.Content);
        StringAssert.Contains(text, "He");
        StringAssert.Contains(text, "lo");
    }

    [TestMethod]
    public async Task AnswerAsync_AnEncapsulatedRequestForAScriptedPath_GetsTheRoutesAnswer()
    {
        var routes = new ScriptedHttpResponses();
        routes.Add("GET", "/scripted", 418, "teapot", null, "X-Route: yes", null, false);
        var rig = NewRig(routes: routes);

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/scripted"));

        Assert.AreEqual(418, inner.Status);
        Assert.AreEqual("teapot", Encoding.ASCII.GetString(inner.Content));
        Assert.IsTrue(inner.Fields.Any(field => field.Name == "x-route" && field.Value == "yes"));
    }

    [TestMethod]
    public async Task AnswerAsync_AnEncapsulatedRequestNeedingALoginWithoutOne_Is401InsideTheEncapsulationAndTheOuterPostIsAnonymous()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, ["Basic realm=\"surl\""], null));
        var rig = NewRig(policy: policy);

        var (outer, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/file.txt"));

        Assert.AreEqual(200, outer.Status.Code);
        Assert.AreEqual(401, inner.Status);
        Assert.IsTrue(inner.Fields.Any(field => field.Name == "www-authenticate"));
    }

    [TestMethod]
    public async Task AnswerAsync_AnErrorFaultOnTheInnerPath_IsAnInner503InsideAnOuter200()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = "/file.txt", Reply = "503" });
        var rig = NewRig(plan: plan);

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/file.txt"));

        Assert.AreEqual(503, inner.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_AnErrorFaultOnTheGatewayPath_AnswersInsteadOfTheGateway()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = GatewayPath, Reply = "503" });
        var rig = NewRig(plan: plan);

        var answer = await rig.Handler.AnswerAsync(Plain("GET", GatewayPath), Token);

        Assert.AreEqual(503, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ADropFaultOnTheInnerPath_DropsTheOuterExchange()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command, Path = "/file.txt" });
        var rig = NewRig(plan: plan);
        var sealedRequest = rig.Client.Seal(ObliviousGatewayTestClient.Get("/file.txt"));

        var answer = await rig.Handler.AnswerAsync(Post(sealedRequest.Message), Token);

        Assert.IsTrue(answer.DropsExchange);
        Assert.IsEmpty(rig.Events.Events.OfType<ObliviousRequestEvent>());
    }

    [TestMethod]
    public async Task AnswerAsync_AnInnerRequest_PublishesOneEventWithTheOuterExchangeIdAndNoQueryKeyOrField()
    {
        var rig = NewRig();

        await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/file.txt?token=secret", "target.test", new BinaryHttpField("authorization", "Bearer hunter2")));

        var published = Assert.ContainsSingle(rig.Events.Events.OfType<ObliviousRequestEvent>());
        Assert.AreEqual(rig.Context.ExchangeId, published.ExchangeId);
        Assert.AreEqual("http", published.Scheme);
        Assert.AreEqual(new ObliviousRequestEvent(rig.Context.ExchangeId, "http", "https", "GET", "target.test", "/file.txt", 200), published with { Sequence = 0, At = default });
        Assert.IsFalse(published.ToString().Contains("secret", StringComparison.Ordinal) || published.ToString().Contains("hunter2", StringComparison.Ordinal));
        Assert.IsFalse(string.Join('\n', rig.Log.Notes).Contains("hunter2", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task AnswerAsync_AnInnerExpectContinue_Is417InsideTheEncapsulation()
    {
        var rig = NewRig();

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/file.txt", "example.test", new BinaryHttpField("expect", "100-continue")));

        Assert.AreEqual(417, inner.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_AnInnerPostWithContent_ReachesTheInnerHandlerWithItsBody()
    {
        byte[]? seen = null;
        var rig = NewRig(chain: answerer => new CapturingHandler(async request =>
        {
            using var copy = new MemoryStream();
            await request.Body.CopyToAsync(copy, Token);
            Assert.AreEqual(7L, request.Body.AnnouncedLength);
            seen = copy.ToArray();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Assert.AreEqual(HttpRequestBodyDiscardOutcome.Discarded, await request.Body.DiscardAsync(hash, Token));
            Assert.IsFalse(request.Body.IsAnnounced);
            Assert.IsNull(new HttpRequest("GET", "/", null, [], request.Body).Authority);

            return Simple(204);
        }));
        var post = new BinaryHttpRequest("POST", "https", string.Empty, "/up", [], "payload"u8.ToArray(), []);

        var (_, inner) = await ExchangeAsync(rig, post);

        Assert.AreEqual(204, inner.Status);
        CollectionAssert.AreEqual("payload"u8.ToArray(), seen);
        Assert.AreEqual("/up", rig.Events.Events.OfType<ObliviousRequestEvent>().Single().Path);
    }

    private sealed class CapturingHandler(Func<HttpRequest, Task<HttpAnswer>> answer) : IHttpRequestHandler
    {
        public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken) => answer(request);
    }

    private static HttpAnswer Simple(int status, IReadOnlyList<KeyValuePair<string, string>>? fields = null, HttpAnswerBody? body = null) =>
        new(new HttpStatus(status, "x"), fields ?? [], body ?? HttpAnswerBody.None, IsRefusal: false, LeavesRequestBodyUnread: false);

    [TestMethod]
    public async Task AnswerAsync_AnInnerAnswerTheSealCannotCarry_IsAnEncapsulated502()
    {
        var rig = NewRig(chain: _ => new CapturingHandler(_ => Task.FromResult(Simple(200, [new("x-bad", "Ā")]))));

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/x"));

        Assert.AreEqual(502, inner.Status);
        Assert.AreEqual("bad gateway", Encoding.ASCII.GetString(inner.Content));
        Assert.AreEqual(502, rig.Events.Events.OfType<ObliviousRequestEvent>().Single().Status);
    }

    [TestMethod]
    public async Task AnswerAsync_AnInnerInformationalAnswer_IsAnEncapsulated502()
    {
        var rig = NewRig(chain: _ => new CapturingHandler(_ => Task.FromResult(Simple(101))));

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/x"));

        Assert.AreEqual(502, inner.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_AnInnerAnswerDropsConnectionFields()
    {
        var rig = NewRig(chain: _ => new CapturingHandler(_ => Task.FromResult(Simple(200, [new("Connection", "close"), new("Transfer-Encoding", "chunked"), new("X-Keep", "1")], new HttpAnswerBody.Bytes("ok"u8.ToArray())))));

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/x"));

        CollectionAssert.AreEqual(new[] { "x-keep" }, inner.Fields.Select(field => field.Name).ToArray());
        Assert.AreEqual("ok", Encoding.ASCII.GetString(inner.Content));
    }

    [TestMethod]
    public async Task AnswerAsync_AnInnerBodyPastTheLimit_IsAnEncapsulated502()
    {
        var big = new byte[ObliviousGatewayEndpoint.MaxEncapsulatedBytes + 1];
        var rig = NewRig(chain: _ => new CapturingHandler(_ => Task.FromResult(Simple(200, [], new HttpAnswerBody.Bytes(big)))));

        var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/x"));

        Assert.AreEqual(502, inner.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_AnInnerFileBodyPastTheLimit_IsAnEncapsulated502WithoutReadingIt()
    {
        var rigContext = NewRig().Context;
        const long HugeLength = 10_000_000;
        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var mapping = store.MapRequestPathForCaller("/file.txt", ContentCaller.ForExchange(rigContext, null));
        var huge = new HttpAnswerBody.ContentFile(store, mapping, ContentByteRange.Select(HugeLength, 0, ObliviousGatewayEndpoint.MaxEncapsulatedBytes));
        var parts = new HttpAnswerBody.ContentFileParts(store, mapping, [new ContentFilePart(ReadOnlyMemory<byte>.Empty, ContentByteRange.Select(HugeLength, 0, ObliviousGatewayEndpoint.MaxEncapsulatedBytes))], ReadOnlyMemory<byte>.Empty);

        foreach (var body in new HttpAnswerBody[] { huge, parts })
        {
            var rig = NewRig(chain: _ => new CapturingHandler(_ => Task.FromResult(Simple(200, [], body))));

            var (_, inner) = await ExchangeAsync(rig, ObliviousGatewayTestClient.Get("/x"));

            Assert.AreEqual(502, inner.Status);
        }
    }

    [TestMethod]
    public async Task AnswerAsync_AnInnerStreamedBody_IsCollectedAndAnEndlessOneIsCutAt502()
    {
        var finite = new HttpAnswerBody.Streamed(async (write, token) =>
        {
            await write("one,"u8.ToArray(), token);
            await write("two"u8.ToArray(), token);
        });
        var endless = new HttpAnswerBody.Streamed(async (write, token) =>
        {
            var piece = new byte[4096];
            while (true)
            {
                token.ThrowIfCancellationRequested();
                await write(piece, token);
            }
        });

        var okRig = NewRig(chain: _ => new CapturingHandler(_ => Task.FromResult(Simple(200, [], finite))));
        var (_, ok) = await ExchangeAsync(okRig, ObliviousGatewayTestClient.Get("/x"));
        var cutRig = NewRig(chain: _ => new CapturingHandler(_ => Task.FromResult(Simple(200, [], endless))));
        var (_, cut) = await ExchangeAsync(cutRig, ObliviousGatewayTestClient.Get("/x"));

        Assert.AreEqual("one,two", Encoding.ASCII.GetString(ok.Content));
        Assert.AreEqual(502, cut.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ANonStreamedProducerCancelledByTheExchange_ThrowsToo()
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var rig = NewRig(chain: _ => new CapturingHandler(_ => Task.FromResult(Simple(200, [], new HttpAnswerBody.Streamed((_, token) => Task.FromCanceled(token))))));
        var sealedRequest = rig.Client.Seal(ObliviousGatewayTestClient.Get("/x"));
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Handler.AnswerAsync(Post(sealedRequest.Message), cancelled.Token));
    }

    [TestMethod]
    public async Task AnswerAsync_WrongMediaType_Is415AndAMissingOneToo()
    {
        var rig = NewRig();

        var wrong = await rig.Handler.AnswerAsync(Post([1], contentType: "text/plain"), Token);
        var missing = await rig.Handler.AnswerAsync(Post([1], contentType: null), Token);

        Assert.AreEqual(415, wrong.Status.Code);
        Assert.AreEqual(415, missing.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_AMediaTypeWithParametersAndOtherCase_IsAccepted()
    {
        var rig = NewRig();
        var sealedRequest = rig.Client.Seal(ObliviousGatewayTestClient.Get("/file.txt"));

        var answer = await rig.Handler.AnswerAsync(Post(sealedRequest.Message, contentType: "Message/OHTTP-REQ; x=1"), Token);

        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ABodyTheServerCannotRead_Is400()
    {
        var rig = NewRig();

        var answer = await rig.Handler.AnswerAsync(Post([1], requestBody: new GatewayBody([1], isReadable: false)), Token);

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ADeclaredBodyPastTheLimit_Is413BeforeAnyByteIsRead()
    {
        var rig = NewRig();

        var answer = await rig.Handler.AnswerAsync(Post([1], requestBody: new GatewayBody([], announced: ObliviousGatewayEndpoint.MaxEncapsulatedBytes + 1L)), Token);

        Assert.AreEqual(413, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ABodyThatGoesPastTheLimitWhileRead_Is413()
    {
        var rig = NewRig();
        var big = new byte[ObliviousGatewayEndpoint.MaxEncapsulatedBytes + 1];

        var answer = await rig.Handler.AnswerAsync(Post(big, requestBody: new GatewayBody(big, announced: 1)), Token);

        Assert.AreEqual(413, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ABodyCutOffWhileRead_IsRefusedAsAMalformedBody()
    {
        var rig = NewRig();

        var answer = await rig.Handler.AnswerAsync(Post([1], requestBody: new GatewayBody([1, 2, 3], outcome: HttpRequestBodyDiscardOutcome.Incomplete)), Token);

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_APostWithNoBody_Is422Truncated()
    {
        var rig = NewRig();

        var answer = await rig.Handler.AnswerAsync(Post([], requestBody: new GatewayBody([], isAnnounced: false)), Token);

        Assert.AreEqual(422, answer.Status.Code);
        StringAssert.Contains(Encoding.ASCII.GetString(BodyOf(answer)), "encapsulated request truncated");
    }

    [TestMethod]
    public async Task AnswerAsync_UnknownKeyUnsupportedSuiteOrTamperedBytes_Are422WithTheKeyProblemTypeAndNoKeyMaterial()
    {
        var rig = NewRig();
        var binary = BinaryHttpWriter.WriteRequest(ObliviousGatewayTestClient.Get("/file.txt"), BinaryHttpLengthKind.Known);
        var tampered = rig.Client.SealBytes(binary).Message;
        tampered[^1] ^= 0xFF;
        var badKem = rig.Client.SealBytes(binary).Message;
        badKem[1] = 0x00;
        badKem[2] = 0x10;
        var cases = new (byte[] Message, string Title)[]
        {
            (rig.Client.SealBytes(binary, keyId: 9).Message, "key identifier unknown"),
            (rig.Client.SealBytes(binary, aeadId: 0x0002).Message, "key configuration not supported"),
            (badKem, "key configuration not supported"),
            (tampered, "encapsulated request could not be opened"),
        };

        foreach (var (message, title) in cases)
        {
            var answer = await rig.Handler.AnswerAsync(Post(message), Token);

            Assert.AreEqual(422, answer.Status.Code, title);
            Assert.AreEqual("application/problem+json", FieldOf(answer, "Content-Type"));
            var text = Encoding.ASCII.GetString(BodyOf(answer));
            Assert.AreEqual($"{{\"type\":\"https://iana.org/assignments/http-problem-types#ohttp-key\",\"title\":\"{title}\"}}", text);
            Assert.IsFalse(Convert.ToHexString(rig.Endpoint.Key.PublicKey).Length > 0 && text.Contains(Convert.ToHexString(rig.Endpoint.Key.PublicKey), StringComparison.OrdinalIgnoreCase));
        }
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestThatOpensToMalformedBinaryHttp_IsAnOuter200HoldingASealed400AndNoRequestEvent()
    {
        var rig = NewRig();
        byte[][] malformed =
        [
            [0x07, 0x01],
            [0x00],
            [0x00, 0x03, 0x47, 0x45, 0x54],
            [0x00, 0x3F, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF],
            [],
        ];

        foreach (var inner in malformed)
        {
            var sealedRequest = rig.Client.SealBytes(inner);
            var answer = await rig.Handler.AnswerAsync(Post(sealedRequest.Message), Token);

            Assert.AreEqual(200, answer.Status.Code, Convert.ToHexString(inner));
            Assert.AreEqual("message/ohttp-res", FieldOf(answer, "Content-Type"));
            var (status, _, content) = ObliviousGatewayTestClient.Open(sealedRequest, BodyOf(answer));
            Assert.AreEqual(400, status, Convert.ToHexString(inner));
            Assert.AreEqual("bad request", Encoding.ASCII.GetString(content));
        }

        Assert.IsEmpty(rig.Events.Events.OfType<ObliviousRequestEvent>());
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestThatOpensToTooManyFields_IsAnOuter200HoldingASealed413AndNoRequestEvent()
    {
        var rig = NewRig();
        var fields = Enumerable.Range(0, 1001).Select(index => new BinaryHttpField($"x{index}", "v")).ToArray();
        var sealedRequest = rig.Client.Seal(ObliviousGatewayTestClient.Get("/", "example.test", fields));

        var answer = await rig.Handler.AnswerAsync(Post(sealedRequest.Message), Token);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("message/ohttp-res", FieldOf(answer, "Content-Type"));
        Assert.AreEqual(413, ObliviousGatewayTestClient.Open(sealedRequest, BodyOf(answer)).Status);
        Assert.IsEmpty(rig.Events.Events.OfType<ObliviousRequestEvent>());
    }

    [TestMethod]
    public void Constructor_BadArguments_AreRefused()
    {
        var key = OhttpGatewayKey.Create(1, new SeededOhttpRandom(1));
        var random = new SeededOhttpRandom(2);

        Assert.ThrowsExactly<ArgumentNullException>(() => new ObliviousGatewayEndpoint(null!, random, "/g"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObliviousGatewayEndpoint(key, null!, "/g"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObliviousGatewayEndpoint(key, random, null!));
        Assert.ThrowsExactly<ArgumentException>(() => new ObliviousGatewayEndpoint(key, random, "g"));
        Assert.ThrowsExactly<ArgumentException>(() => new ObliviousGatewayEndpoint(key, random, "/a/../b"));
        Assert.ThrowsExactly<ArgumentException>(() => new ObliviousGatewayEndpoint(key, random, "/a?b"));
        Assert.AreEqual("/g", new ObliviousGatewayEndpoint(key, random, "/g").GatewayPath);
    }

    [TestMethod]
    public async Task CopyToAsync_ABufferedBodyWithoutADestination_IsRefused()
    {
        var body = new BufferedRequestBody("x"u8.ToArray());

        await Assert.ThrowsAsync<ArgumentNullException>(() => body.CopyToAsync(null!, Token));
        Assert.IsNull(new BufferedRequestBody(ReadOnlyMemory<byte>.Empty).AnnouncedLength);
        Assert.IsFalse(new BufferedRequestBody(ReadOnlyMemory<byte>.Empty).IsAnnounced);
    }

    [TestMethod]
    public async Task ServeAsync_Http11_ServesTheKeysThenAnEncapsulatedExchange()
    {
        var endpoint = NewEndpoint();
        var client = new ObliviousGatewayTestClient(endpoint.Key);
        var sealedRequest = client.Seal(ObliviousGatewayTestClient.Get("/file.txt"));
        var server = new HttpProtocolServer(new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy()) { ObliviousGateway = endpoint };
        ReadOnlyMemory<byte>[] chunks =
        [
            Ascii("GET /.well-known/ohttp-gateway HTTP/1.1\r\nHost: x\r\nAccept: application/ohttp-keys\r\n\r\n"),
            new byte[] { }.Concat(Ascii($"POST /gateway HTTP/1.1\r\nHost: x\r\nContent-Type: message/ohttp-req\r\nContent-Length: {sealedRequest.Message.Length}\r\nConnection: close\r\n\r\n")).Concat(sealedRequest.Message).ToArray(),
        ];
        var connection = new InMemoryConnection(chunks);
        var events = new RecordingSurlEventPublisher();

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token) with { Events = events });

        var written = connection.WrittenBytes;
        var text = Latin1(written);
        StringAssert.StartsWith(text, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(text, "Content-Type: application/ohttp-keys\r\n");
        StringAssert.Contains(text, "Content-Type: message/ohttp-res\r\n");
        var bodyStart = text.LastIndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
        var inner = ObliviousGatewayTestClient.Open(sealedRequest, written[bodyStart..]);
        Assert.AreEqual(200, inner.Status);
        Assert.AreEqual(FileBody, Encoding.ASCII.GetString(inner.Content));
        Assert.ContainsSingle(events.Events.OfType<ObliviousRequestEvent>());
    }

    [TestMethod]
    public async Task ServeAsync_Http11WithoutTheOptIn_TheGatewayPathIsAMissingFile()
    {
        var connection = new InMemoryConnection([Ascii("GET /.well-known/ohttp-gateway HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n")]);

        await Server().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token));

        StringAssert.StartsWith(Latin1(connection.WrittenBytes), "HTTP/1.1 404 ");
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeStreamAsync_Http2_AnswersAnEncapsulatedExchange()
    {
        var rig = NewRig();
        var sealedRequest = rig.Client.Seal(ObliviousGatewayTestClient.Get("/file.txt"), HpkeAead.ChaCha20Poly1305);
        var stream = new Http2TestStream(new Http2RequestHead("POST", GatewayPath, "127.0.0.1:18050", [new("content-type", RequestType)], sealedRequest.Message.Length, false), isBodyAnnounced: true, Token);
        stream.Receive(sealedRequest.Message);
        stream.End();

        await new Http2StreamAnswerWriter(rig.Handler, rig.Context).ServeStreamAsync(stream.Stream, Token);

        var response = Http2TestClient.Responses(stream.Connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("message/ohttp-res", response.Fields.Single(field => field.Name == "content-type").Value);
        var inner = ObliviousGatewayTestClient.Open(sealedRequest, response.Body.ToArray());
        Assert.AreEqual(FileBody, Encoding.ASCII.GetString(inner.Content));
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task Http3ProtocolServer_ServesTheKeysAndAnEncapsulatedExchange()
    {
        var endpoint = NewEndpoint();
        var client = new ObliviousGatewayTestClient(endpoint.Key);
        var sealedRequest = client.Seal(ObliviousGatewayTestClient.Get("/file.txt"));
        using var h3 = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), ObliviousGateway = endpoint };
        await h3.StartAsync(Token);

        h3.Send(0, h3.Request("GET", "/.well-known/ohttp-gateway"), fin: true);
        await h3.UntilAsync(() => h3.HasEnded(0), Token);
        h3.Send(4, [.. h3.Request("POST", GatewayPath, ("content-type", RequestType)), .. Http3TestClient.Frame(Http3FrameType.Data, sealedRequest.Message)], fin: true);
        await h3.UntilAsync(() => h3.HasEnded(4), Token);

        Assert.AreEqual("application/ohttp-keys", h3.Response(0).Fields.Single(field => field.Name == "content-type").Value);
        var issued = h3.Response(4);
        Assert.AreEqual("200", issued.Status);
        var inner = ObliviousGatewayTestClient.Open(sealedRequest, Encoding.Latin1.GetBytes(issued.BodyText));
        Assert.AreEqual(200, inner.Status);
        Assert.AreEqual(FileBody, Encoding.ASCII.GetString(inner.Content));
    }
}
