using System.Net;
using System.Text;
using Surl.Cryptography.Hpke;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.DnsQuery.DnsHttp2TestFrames;
using static Surl.Extended.Protocol.DnsQuery.DnsTestQueries;
using static Surl.Extended.Protocol.DnsQuery.ObliviousDohTestClient;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The DNS over HTTPS handler as an Oblivious DoH target (ADR-0222 decision 3; RFC 9230 sections 4 and 6), over HTTP/1.1 and
/// HTTP/2. Queries are sealed by <see cref="ObliviousDohTestClient"/>, written from the RFC's steps, and answers are opened by it.
/// </summary>
[TestClass]
public sealed class DnsOverHttpsHandlerObliviousTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AnswerAsync_ConfigsGetWhenOptedIn_Answers200WithTheConfigsAsOctetStreamAndNoCacheField()
    {
        var run = await SendAsync("GET /.well-known/odohconfigs HTTP/1.1\r\nHost: a\r\nConnection: close\r\n\r\n");

        var (head, body) = Split(run.Written);
        StringAssert.StartsWith(head, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(head, "\r\nContent-Type: application/octet-stream\r\n");
        Assert.DoesNotContain("Cache-Control", head);
        CollectionAssert.AreEqual(Target().Configs, body);
        Assert.IsEmpty(run.Events.Events);
    }

    [TestMethod]
    public async Task AnswerAsync_ConfigsGetWhenNotOptedIn_Answers404AsBefore()
    {
        var run = await SendAsync("GET /.well-known/odohconfigs HTTP/1.1\r\nHost: a\r\nConnection: close\r\n\r\n", optedIn: false);

        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 404 Not Found\r\n");
    }

    [TestMethod]
    public async Task AnswerAsync_ConfigsHead_AnswersTheHeadWithTheConfigsLengthAndNoBody()
    {
        var run = await SendAsync("HEAD /.well-known/odohconfigs HTTP/1.1\r\nHost: a\r\nConnection: close\r\n\r\n");

        var (head, body) = Split(run.Written);
        StringAssert.StartsWith(head, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(head, $"\r\nContent-Length: {Target().Configs.Length}\r\n");
        Assert.IsEmpty(body);
    }

    [TestMethod]
    [DataRow("POST")]
    [DataRow("PUT")]
    [DataRow("DELETE")]
    public async Task AnswerAsync_ConfigsOtherMethod_Answers405WithAllowGetHead(string method)
    {
        var run = await SendAsync($"{method} /.well-known/odohconfigs HTTP/1.1\r\nHost: a\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");

        var head = Split(run.Written).Head;
        StringAssert.StartsWith(head, "HTTP/1.1 405 Method Not Allowed\r\n");
        StringAssert.Contains(head, "\r\nAllow: GET, HEAD\r\n");
    }

    [TestMethod]
    public async Task AnswerAsync_SealedQueryForANameInTheZone_Answers200AndTheClientOpensTheZonesAnswer()
    {
        var query = Query("web.example.test", 1, id: 0x1234);
        var plaintext = Plaintext(query, new byte[10]);
        var sealedQuery = SealQuery(Target().KeyId, plaintext, out var context);

        var run = await SendAsync(PostHead(sealedQuery.Length), sealedQuery);

        var (head, body) = Split(run.Written);
        StringAssert.StartsWith(head, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(head, "\r\nContent-Type: application/oblivious-dns-message\r\n");
        StringAssert.Contains(head, "\r\nCache-Control: no-store\r\n");
        AssertIsTheZonesAnswer(OpenAnswer(body, context, plaintext));
    }

    [TestMethod]
    public async Task ServeStreamAsync_SealedQueryForANameInTheZone_AnswersOverHttp2()
    {
        var plaintext = Plaintext(Query("web.example.test", 1, id: 0x1234), []);
        var sealedQuery = SealQuery(Target().KeyId, plaintext, out var context);
        var events = new RecordingSurlEventPublisher();
        var client = new DnsHttp2TestFrames();

        var written = await ServeHttp2Async(
            events,
            client.Request(1, "POST", "/dns-query", endStream: false, ("content-type", DnsOverHttpsHandler.ObliviousMediaType), ("content-length", sealedQuery.Length.ToString())),
            Data(1, sealedQuery, endStream: true));

        var (fields, body, ended, _) = Response(written, 1);
        StringAssert.StartsWith(Text(fields), ":status: 200\n");
        StringAssert.Contains(Text(fields), "content-type: application/oblivious-dns-message");
        StringAssert.Contains(Text(fields), "cache-control: no-store");
        Assert.IsTrue(ended);
        AssertIsTheZonesAnswer(OpenAnswer(body, context, plaintext));
        Assert.AreEqual(200, events.Events.OfType<ObliviousDnsEvent>().Single().Status);
    }

    [TestMethod]
    public async Task ServeStreamAsync_ConfigsGetOverHttp2_AnswersTheConfigs()
    {
        var client = new DnsHttp2TestFrames();

        var written = await ServeHttp2Async(new RecordingSurlEventPublisher(), client.Request(1, "GET", "/.well-known/odohconfigs", endStream: true));

        var (fields, body, _, _) = Response(written, 1);
        StringAssert.StartsWith(Text(fields), ":status: 200\n");
        CollectionAssert.AreEqual(Target().Configs, body);
    }

    [TestMethod]
    public async Task AnswerAsync_TwoAnswersOfDifferentSize_AreTheSameLength()
    {
        var shortQuery = Plaintext(Query("web.example.test", 1), []);
        var longQuery = Plaintext(Query("nope.example.test", 1), []);

        var shortAnswer = Split((await SendAsync(PostHead(SealQuery(Target().KeyId, shortQuery, out _).Length), SealQuery(Target().KeyId, shortQuery, out _))).Written).Body;
        var longAnswer = Split((await SendAsync(PostHead(SealQuery(Target().KeyId, longQuery, out _).Length), SealQuery(Target().KeyId, longQuery, out _))).Written).Body;

        Assert.HasCount(shortAnswer.Length, longAnswer);
    }

    [TestMethod]
    public async Task AnswerAsync_AQueryAnsweredNxdomainOrRefused_PublishesTheNameTheTypeAndTheCode()
    {
        var nxdomain = await QueryEventAsync("nope.example.test");
        var refused = await QueryEventAsync("x.other.invalid");

        Assert.AreEqual(new ObliviousDnsEvent(1, ObliviousDnsEvent.Target, "nope.example.test", "A", "NXDOMAIN", null, null, 200), nxdomain);
        Assert.AreEqual(new ObliviousDnsEvent(1, ObliviousDnsEvent.Target, "x.other.invalid", "A", "REFUSED", null, null, 200), refused);
    }

    [TestMethod]
    public async Task AnswerAsync_AnAnsweredQuery_PublishesTheNameAskedAndTheAnswerAndNoKeyOrCiphertext()
    {
        var answered = await QueryEventAsync("WEB.example.test");

        Assert.AreEqual(new ObliviousDnsEvent(1, "target", "web.example.test", "A", "NOERROR", null, null, 200), answered);
    }

    [TestMethod]
    public async Task AnswerAsync_MalformedMessage_Answers400WithAFixedTextAndAnEventWithNoName()
    {
        var run = await SendAsync(PostHead(3), [1, 2, 3]);

        AssertRefused(run, 400, "HTTP/1.1 400 Bad Request");
    }

    [TestMethod]
    public async Task AnswerAsync_WrongMessageType_Answers400()
    {
        var body = SealQuery(Target().KeyId, Plaintext(Query("web.example.test", 1), []), out _, messageType: 0x02);

        AssertRefused(await SendAsync(PostHead(body.Length), body), 400, "HTTP/1.1 400 Bad Request");
    }

    [TestMethod]
    public async Task AnswerAsync_NonZeroPadding_Answers400()
    {
        var body = SealQuery(Target().KeyId, Plaintext(Query("web.example.test", 1), [0, 1, 0]), out _);

        AssertRefused(await SendAsync(PostHead(body.Length), body), 400, "HTTP/1.1 400 Bad Request");
    }

    [TestMethod]
    public async Task AnswerAsync_FailedDecryption_Answers400()
    {
        var body = SealQuery(Target().KeyId, Plaintext(Query("web.example.test", 1), []), out _);
        body[^1] ^= 0x01;

        AssertRefused(await SendAsync(PostHead(body.Length), body), 400, "HTTP/1.1 400 Bad Request");
    }

    [TestMethod]
    public async Task AnswerAsync_UnknownKeyId_Answers401BeforeDecryptionEvenWhenTheBodyIsCorrupt()
    {
        var body = SealQuery(new byte[32], Plaintext(Query("web.example.test", 1), []), out _);
        body[^1] ^= 0x01;

        AssertRefused(await SendAsync(PostHead(body.Length), body), 401, "HTTP/1.1 401 Unauthorized");
    }

    [TestMethod]
    public async Task AnswerAsync_ADnsMessageThatIsAResponse_Answers400BecauseTheAnswererDropsIt()
    {
        var plaintext = Plaintext(Convert.FromHexString("123480000000000000000000"), []);
        var body = SealQuery(Target().KeyId, plaintext, out _);

        var run = await SendAsync(PostHead(body.Length), body);

        var answered = run.Events.Events.OfType<ObliviousDnsEvent>().Single();
        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 400 Bad Request\r\n");
        Assert.IsNull(answered.Name);
        Assert.AreEqual(400, answered.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ADnsMessageWithNoQuestion_IsAnsweredAndPublishedWithNoName()
    {
        var plaintext = Plaintext(Convert.FromHexString("123401000000000000000000"), []);
        var body = SealQuery(Target().KeyId, plaintext, out var context);

        var run = await SendAsync(PostHead(body.Length), body);

        var answered = run.Events.Events.OfType<ObliviousDnsEvent>().Single();
        Assert.IsNull(answered.Name);
        Assert.AreEqual("FORMERR", answered.ResponseCode);
        Assert.AreEqual(DnsResponseCode.FormatError, ReadWhole(OpenAnswer(Split(run.Written).Body, context, plaintext)).Header.ResponseCode);
    }

    [TestMethod]
    public async Task AnswerAsync_BodyAnnouncedPastTheLimit_Answers413()
    {
        var run = await SendAsync(PostHead(DnsOverHttpsHandler.MaxObliviousMessageLength + 1), [1]);

        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 413 Content Too Large\r\n");
    }

    [TestMethod]
    public async Task AnswerAsync_BodyAtTheLimit_IsReadAndAnsweredAsMalformed()
    {
        var run = await SendAsync(PostHead(DnsOverHttpsHandler.MaxObliviousMessageLength), new byte[DnsOverHttpsHandler.MaxObliviousMessageLength]);

        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 400 Bad Request\r\n");
    }

    [TestMethod]
    public async Task AnswerAsync_ObliviousQueryWhenNotOptedIn_Answers415AsBefore()
    {
        var run = await SendAsync(PostHead(3), [1, 2, 3], optedIn: false);

        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 415 Unsupported Media Type\r\n");
    }

    [TestMethod]
    public async Task AnswerAsync_PlainDnsMessagePostWhenOptedIn_IsAnsweredAsBefore()
    {
        var query = Query("web.example.test", 1, id: 0);
        var head = $"POST /dns-query HTTP/1.1\r\nHost: a\r\nContent-Type: application/dns-message\r\nContent-Length: {query.Length}\r\nConnection: close\r\n\r\n";

        var run = await SendAsync(head, query);

        StringAssert.Contains(Split(run.Written).Head, "\r\nContent-Type: application/dns-message\r\n");
        Assert.IsEmpty(run.Events.Events);
    }

    [TestMethod]
    public async Task AnswerAsync_ObliviousUnreadableBody_Answers400()
    {
        var handler = new DnsOverHttpsHandler(DnsTestZones.LoadExample(), Context(new RecordingSurlEventPublisher(), new ScriptedFaultPlan()), obliviousTarget: Target());
        var request = new HttpRequest("POST", "/dns-query", "a", [new("Content-Type", DnsOverHttpsHandler.ObliviousMediaType)], new UnreadableBody());

        var answer = await handler.AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_QueryUnderADropRule_DropsTheExchangeWithNothingSent()
    {
        var plaintext = Plaintext(Query("web.example.test", 1), []);
        var body = SealQuery(Target().KeyId, plaintext, out _);
        var drop = new FaultRule("x1", FaultKind.Drop) { Scheme = "dns", Command = "A", Path = "web.example.test", Stage = FaultStage.Command };

        var run = await SendAsync(PostHead(body.Length), body, faults: new ScriptedFaultPlan(drop));

        Assert.IsEmpty(run.Written);
        Assert.IsEmpty(run.Events.Events.OfType<ObliviousDnsEvent>());
    }

    [TestMethod]
    public async Task AnswerAsync_QueryUnderAChosenErrorRule_IsAnsweredWithThatCodeInsideTheSealedAnswer()
    {
        var plaintext = Plaintext(Query("web.example.test", 1), []);
        var body = SealQuery(Target().KeyId, plaintext, out var context);
        var error = new FaultRule("f1", FaultKind.Error) { Scheme = "dns", Command = "A", Path = "web.example.test", Reply = "2" };

        var run = await SendAsync(PostHead(body.Length), body, faults: new ScriptedFaultPlan(error));

        Assert.AreEqual(DnsResponseCode.ServerFailure, ReadWhole(OpenAnswer(Split(run.Written).Body, context, plaintext)).Header.ResponseCode);
        Assert.AreEqual("SERVFAIL", run.Events.Events.OfType<ObliviousDnsEvent>().Single().ResponseCode);
    }

    [TestMethod]
    [DataRow(DnsResponseCode.NoError, "NOERROR")]
    [DataRow(DnsResponseCode.FormatError, "FORMERR")]
    [DataRow(DnsResponseCode.ServerFailure, "SERVFAIL")]
    [DataRow(DnsResponseCode.NonExistentDomain, "NXDOMAIN")]
    [DataRow(DnsResponseCode.NotImplemented, "NOTIMP")]
    [DataRow(DnsResponseCode.Refused, "REFUSED")]
    [DataRow(DnsResponseCode.NotAuthoritative, "NOTAUTH")]
    [DataRow((DnsResponseCode)11, "RCODE11")]
    public void ResponseCodeName_AResponseCode_IsItsMnemonicOrItsNumber(DnsResponseCode code, string expected) =>
        Assert.AreEqual(expected, DnsOverHttpsHandler.ResponseCodeName(code));

    private static ObliviousDohTarget Target() => new(TargetPrivateKey, new SeededObliviousDohRandom(7));

    private static string PostHead(int contentLength) =>
        $"POST /dns-query HTTP/1.1\r\nHost: a\r\nContent-Type: application/oblivious-dns-message\r\nContent-Length: {contentLength}\r\nConnection: close\r\n\r\n";

    private static (string Head, byte[] Body) Split(byte[] written)
    {
        var end = written.AsSpan().IndexOf("\r\n\r\n"u8) + 4;
        return (Encoding.ASCII.GetString(written[..end]), written[end..]);
    }

    // The response plaintext is dns_message then padding, each with a two-byte length; padded to a multiple of 468.
    private static byte[] OpenAnswer(byte[] body, HpkeContext context, byte[] queryPlaintext)
    {
        var plaintext = OpenResponse(body, context, queryPlaintext);
        Assert.IsNotNull(plaintext);
        Assert.AreEqual(0, plaintext.Length % 468);
        var length = (plaintext[0] << 8) | plaintext[1];
        return plaintext[2..(2 + length)];
    }

    private static void AssertIsTheZonesAnswer(byte[] answer)
    {
        var message = ReadWhole(answer);
        Assert.AreEqual(0x1234, message.Header.Id);
        Assert.AreEqual(IPAddress.Parse("192.0.2.80"), ((DnsAddressData)message.Answers.Single().Data).Address);
    }

    private async Task<ObliviousDnsEvent> QueryEventAsync(string name)
    {
        var body = SealQuery(Target().KeyId, Plaintext(Query(name, 1), []), out _);

        var run = await SendAsync(PostHead(body.Length), body);

        return run.Events.Events.OfType<ObliviousDnsEvent>().Single();
    }

    private static void AssertRefused((byte[] Written, RecordingSurlEventPublisher Events) run, int status, string statusLine)
    {
        var (head, body) = Split(run.Written);
        StringAssert.StartsWith(head, statusLine + "\r\n");
        Assert.IsNotEmpty(body);
        Assert.DoesNotContain("application/oblivious-dns-message", head);
        var answered = run.Events.Events.OfType<ObliviousDnsEvent>().Single();
        Assert.AreEqual(new ObliviousDnsEvent(1, ObliviousDnsEvent.Target, null, null, null, null, null, status), answered);
    }

    private async Task<(byte[] Written, RecordingSurlEventPublisher Events)> SendAsync(string head, byte[]? body = null, bool optedIn = true, IFaultPlan? faults = null)
    {
        var events = new RecordingSurlEventPublisher();
        var connection = new InMemoryConnection([(byte[])[.. Encoding.ASCII.GetBytes(head), .. body ?? []]]);
        var context = Context(events, faults ?? new ScriptedFaultPlan());
        var handler = new DnsOverHttpsHandler(DnsTestZones.LoadExample(), context, obliviousTarget: optedIn ? Target() : null);

        await new Http1ConnectionServer(handler, context).ServeAsync(connection);

        return (connection.WrittenBytes, events);
    }

    private async Task<byte[]> ServeHttp2Async(RecordingSurlEventPublisher events, params byte[][] frames)
    {
        var context = Context(events, new ScriptedFaultPlan());
        var handler = new DnsOverHttpsHandler(DnsTestZones.LoadExample(), context, obliviousTarget: Target());
        var connection = new InMemoryConnection([(byte[])[.. Start, .. frames.SelectMany(frame => frame)]]);

        await new Http2ConnectionServer(handler, context, connection).ServeAsync();

        return connection.WrittenBytes;
    }

    private ExchangeContext Context(RecordingSurlEventPublisher events, IFaultPlan faults) => new ExchangeContext(
        1,
        new ListenUrl("dns", "127.0.0.1", 443).WithBoundPort(443),
        new IPEndPoint(IPAddress.Loopback, 443),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ManualTimeProvider(),
        TestContext.CancellationToken) with
    { Events = events, Faults = faults };

    private sealed class UnreadableBody : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => null;

        public bool IsReadable => false;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(System.Security.Cryptography.IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
