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
/// The DNS over HTTPS handler as an Oblivious DoH proxy (ADR-0222 decision 4; RFC 9230 sections 4.1, 4.3 and 4.5), over HTTP/1.1 and
/// HTTP/2. The far end is the handler as a target, whose answer is replayed through the in-memory TLS connector.
/// </summary>
[TestClass]
public sealed class DnsOverHttpsHandlerObliviousProxyTests
{
    private const string ProxyPath = "/odoh-proxy?targethost=target.test&targetpath=%2Fdns-query";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AnswerAsync_ASealedQuery_ReachesTheTargetWithOnlyTheAllowedFieldsAndItsSealedAnswerComesBackUnchanged()
    {
        var plaintext = Plaintext(Query("web.example.test", 1, id: 0x1234), new byte[10]);
        var sealedQuery = SealQuery(Target().KeyId, plaintext, out var context);
        var forwarded = ForwardedRequest(sealedQuery);
        var targetAnswer = await TargetAnswersAsync(forwarded);
        var targetConnection = new InMemoryConnection([targetAnswer]);

        var run = await SendAsync(
            ProxyHead(ProxyPath, sealedQuery.Length, "User-Agent: a-client/1.0\r\nCookie: id=1\r\nAuthorization: Bearer x\r\nX-Forwarded-For: 203.0.113.9\r\nVia: 1.1 p\r\nOrigin: https://o.test\r\nReferer: https://r.test/\r\n"),
            sealedQuery,
            connector: new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, targetConnection));

        CollectionAssert.AreEqual(forwarded, targetConnection.WrittenBytes);
        var forwardedText = Encoding.ASCII.GetString(targetConnection.WrittenBytes[..^sealedQuery.Length]);
        foreach (var identifying in new[] { "User-Agent", "Cookie", "Authorization", "Forwarded", "Via", "Origin", "Referer", "203.0.113.9", "50000", "127.0.0.1" })
        {
            Assert.DoesNotContain(identifying, forwardedText);
        }

        var (head, body) = Split(run.Written);
        StringAssert.StartsWith(head, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(head, "\r\nContent-Type: application/oblivious-dns-message\r\n");
        StringAssert.Contains(head, "\r\nProxy-Status: surl; received-status=200\r\n");
        CollectionAssert.AreEqual(Split(targetAnswer).Body, body);
        var answer = ReadWhole(OpenAnswer(body, context, plaintext));
        Assert.AreEqual(IPAddress.Parse("192.0.2.80"), ((DnsAddressData)answer.Answers.Single().Data).Address);
    }

    [TestMethod]
    public async Task AnswerAsync_ARelayedQuery_PublishesAProxyEventWithTheTargetAndNoName()
    {
        var sealedQuery = SealQuery(Target().KeyId, Plaintext(Query("web.example.test", 1), []), out _);
        var targetAnswer = await TargetAnswersAsync(ForwardedRequest(sealedQuery));

        var run = await SendAsync(ProxyHead(ProxyPath, sealedQuery.Length), sealedQuery, connector: Connector(targetAnswer));

        Assert.AreEqual(new ObliviousDnsEvent(1, ObliviousDnsEvent.Proxy, null, null, null, "target.test", "/dns-query", 200), run.Events.Events.OfType<ObliviousDnsEvent>().Single());
    }

    [TestMethod]
    public async Task ServeStreamAsync_ASealedQuery_IsRelayedOverHttp2()
    {
        var sealedQuery = SealQuery(Target().KeyId, Plaintext(Query("web.example.test", 1), []), out _);
        var targetAnswer = await TargetAnswersAsync(ForwardedRequest(sealedQuery));
        var events = new RecordingSurlEventPublisher();
        var client = new DnsHttp2TestFrames();

        var written = await ServeHttp2Async(
            events,
            Connector(targetAnswer),
            client.Request(1, "POST", ProxyPath, endStream: false, ("content-type", DnsOverHttpsHandler.ObliviousMediaType), ("content-length", sealedQuery.Length.ToString())),
            Data(1, sealedQuery, endStream: true));

        var (fields, body, ended, _) = Response(written, 1);
        StringAssert.StartsWith(Text(fields), ":status: 200\n");
        StringAssert.Contains(Text(fields), "proxy-status: surl; received-status=200");
        Assert.IsTrue(ended);
        CollectionAssert.AreEqual(Split(targetAnswer).Body, body);
        Assert.AreEqual(200, events.Events.OfType<ObliviousDnsEvent>().Single().Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ATargetsOwnError_IsReturnedWithItsStatusAndBodyAndReceivedStatus()
    {
        var targetAnswer = Encoding.ASCII.GetBytes("HTTP/1.1 401 Unauthorized\r\nContent-Type: text/plain\r\nContent-Length: 11\r\n\r\nunknown key");

        var run = await SendAsync(ProxyHead(ProxyPath, 3), [1, 2, 3], connector: Connector(targetAnswer));

        var (head, body) = Split(run.Written);
        StringAssert.StartsWith(head, "HTTP/1.1 401 Unauthorized\r\n");
        StringAssert.Contains(head, "\r\nContent-Type: text/plain\r\n");
        StringAssert.Contains(head, "\r\nProxy-Status: surl; received-status=401\r\n");
        Assert.AreEqual("unknown key", Encoding.ASCII.GetString(body));
        Assert.AreEqual(401, run.Events.Events.OfType<ObliviousDnsEvent>().Single().Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ATargetAnswerWithNoBodyAndNoContentType_IsReturnedWithNeither()
    {
        var run = await SendAsync(ProxyHead(ProxyPath, 3), [1, 2, 3], connector: Connector(Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nContent-Length: 0\r\n\r\n")));

        var (head, body) = Split(run.Written);
        StringAssert.StartsWith(head, "HTTP/1.1 204 No Content\r\n");
        Assert.DoesNotContain("Content-Type", head);
        Assert.IsEmpty(body);
    }

    [TestMethod]
    public async Task AnswerAsync_NotOptedIn_Answers404AsBefore()
    {
        var run = await SendAsync(ProxyHead(ProxyPath, 3), [1, 2, 3], connector: null);

        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 404 Not Found\r\n");
        Assert.IsEmpty(run.Events.Events);
    }

    [TestMethod]
    [DataRow("GET")]
    [DataRow("PUT")]
    [DataRow("HEAD")]
    public async Task AnswerAsync_AnotherMethod_Answers405WithAllowPost(string method)
    {
        var run = await SendAsync($"{method} {ProxyPath} HTTP/1.1\r\nHost: a\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", null, connector: new InMemoryOriginTlsConnector());

        var head = Split(run.Written).Head;
        StringAssert.StartsWith(head, "HTTP/1.1 405 Method Not Allowed\r\n");
        StringAssert.Contains(head, "\r\nAllow: POST\r\n");
        Assert.IsEmpty(run.Events.Events);
    }

    [TestMethod]
    [DataRow("application/dns-message")]
    [DataRow("text/plain")]
    public async Task AnswerAsync_AnotherMediaType_Answers415(string mediaType)
    {
        var head = $"POST {ProxyPath} HTTP/1.1\r\nHost: a\r\nContent-Type: {mediaType}\r\nContent-Length: 3\r\nConnection: close\r\n\r\n";

        var run = await SendAsync(head, [1, 2, 3], connector: new InMemoryOriginTlsConnector());

        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 415 Unsupported Media Type\r\n");
    }

    [TestMethod]
    public async Task AnswerAsync_NoContentType_Answers415()
    {
        var head = $"POST {ProxyPath} HTTP/1.1\r\nHost: a\r\nContent-Length: 3\r\nConnection: close\r\n\r\n";

        var run = await SendAsync(head, [1, 2, 3], connector: new InMemoryOriginTlsConnector());

        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 415 Unsupported Media Type\r\n");
    }

    [TestMethod]
    [DataRow("/odoh-proxy")]
    [DataRow("/odoh-proxy?targethost=target.test")]
    [DataRow("/odoh-proxy?targetpath=%2Fdns-query")]
    [DataRow("/odoh-proxy?targethost=a.test&targethost=b.test&targetpath=%2Fx")]
    [DataRow("/odoh-proxy?targethost=target.test&targetpath=%2Fa&targetpath=%2Fb")]
    [DataRow("/odoh-proxy?targethost=&targetpath=%2Fx")]
    [DataRow("/odoh-proxy?targethost=target.test&targetpath=x")]
    [DataRow("/odoh-proxy?targethost=target.test%0D%0AX%3A%201&targetpath=%2Fx")]
    [DataRow("/odoh-proxy?targethost=target.test&targetpath=%2Fx%0D%0AX%3A%201")]
    [DataRow("/odoh-proxy?targethost=target.test:0&targetpath=%2Fx")]
    public async Task AnswerAsync_AMissingRepeatedOrMalformedTarget_Answers400NamingTheRequestError(string target)
    {
        var connector = new InMemoryOriginTlsConnector();

        var run = await SendAsync(ProxyHead(target, 3), [1, 2, 3], connector: connector);

        var head = Split(run.Written).Head;
        StringAssert.StartsWith(head, "HTTP/1.1 400 Bad Request\r\n");
        StringAssert.Contains(head, "\r\nProxy-Status: surl; error=http_request_error\r\n");
        Assert.IsEmpty(connector.Requests);
        Assert.AreEqual(new ObliviousDnsEvent(1, ObliviousDnsEvent.Proxy, null, null, null, null, null, 400), run.Events.Events.OfType<ObliviousDnsEvent>().Single());
    }

    [TestMethod]
    public async Task AnswerAsync_AnEmptyBody_Answers400AndConnectsNowhere()
    {
        var connector = new InMemoryOriginTlsConnector();

        var run = await SendAsync(ProxyHead(ProxyPath, 0), null, connector: connector);

        var head = Split(run.Written).Head;
        StringAssert.StartsWith(head, "HTTP/1.1 400 Bad Request\r\n");
        StringAssert.Contains(head, "\r\nProxy-Status: surl; error=http_request_error\r\n");
        Assert.IsEmpty(connector.Requests);
        Assert.AreEqual(new ObliviousDnsEvent(1, ObliviousDnsEvent.Proxy, null, null, null, "target.test", "/dns-query", 400), run.Events.Events.OfType<ObliviousDnsEvent>().Single());
    }

    [TestMethod]
    public async Task AnswerAsync_ABodyAnnouncedPastTheLimit_Answers413NamingTheRequestError()
    {
        var connector = new InMemoryOriginTlsConnector();

        var run = await SendAsync(ProxyHead(ProxyPath, DnsOverHttpsHandler.MaxObliviousMessageLength + 1), [1], connector: connector);

        var head = Split(run.Written).Head;
        StringAssert.StartsWith(head, "HTTP/1.1 413 Content Too Large\r\n");
        StringAssert.Contains(head, "\r\nProxy-Status: surl; error=http_request_error\r\n");
        Assert.IsEmpty(connector.Requests);
    }

    [TestMethod]
    public async Task AnswerAsync_ABodyAtTheLimit_IsRelayed()
    {
        var run = await SendAsync(
            ProxyHead(ProxyPath, DnsOverHttpsHandler.MaxObliviousMessageLength),
            new byte[DnsOverHttpsHandler.MaxObliviousMessageLength],
            connector: Connector(Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\n\r\n")));

        StringAssert.StartsWith(Split(run.Written).Head, "HTTP/1.1 400 Bad Request\r\n");
        StringAssert.Contains(Split(run.Written).Head, "received-status=400");
    }

    [TestMethod]
    public async Task AnswerAsync_AnUnreadableBody_Answers400NamingTheRequestError()
    {
        var handler = new DnsOverHttpsHandler(DnsTestZones.LoadExample(), Context(new RecordingSurlEventPublisher()), obliviousProxy: Proxy(new InMemoryOriginTlsConnector()));
        var request = new HttpRequest("POST", ProxyPath, "a", [new("Content-Type", DnsOverHttpsHandler.ObliviousMediaType)], new UnreadableBody());

        var answer = await handler.AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsTrue(answer.Fields.Any(field => field.Key == "Proxy-Status" && field.Value == "surl; error=http_request_error"));
    }

    [TestMethod]
    [DataRow(OriginConnectionFailure.NotAllowed, "403 Forbidden", "http_request_denied")]
    [DataRow(OriginConnectionFailure.HostNotFound, "502 Bad Gateway", "destination_not_found")]
    [DataRow(OriginConnectionFailure.Refused, "502 Bad Gateway", "connection_refused")]
    [DataRow(OriginConnectionFailure.TlsHandshakeFailed, "502 Bad Gateway", "tls_protocol_error")]
    [DataRow(OriginConnectionFailure.TimedOut, "504 Gateway Timeout", "connection_timeout")]
    public async Task AnswerAsync_ATargetThatCannotBeReached_AnswersTheRefusalWithProxyStatus(OriginConnectionFailure failure, string statusLine, string error)
    {
        var connector = new InMemoryOriginTlsConnector().ScriptFailure("target.test", 443, failure);

        var run = await SendAsync(ProxyHead(ProxyPath, 3), [1, 2, 3], connector: connector);

        var (head, body) = Split(run.Written);
        StringAssert.StartsWith(head, $"HTTP/1.1 {statusLine}\r\n");
        StringAssert.Contains(head, $"\r\nProxy-Status: surl; error={error}\r\n");
        Assert.DoesNotContain("target.test", Encoding.ASCII.GetString(body));
        Assert.AreEqual(new ObliviousDnsEvent(1, ObliviousDnsEvent.Proxy, null, null, null, "target.test", "/dns-query", int.Parse(statusLine[..3])), run.Events.Events.OfType<ObliviousDnsEvent>().Single());
    }

    [TestMethod]
    public async Task AnswerAsync_ByDefault_AsksTheSeamToVerifyTheCertificateAndWhenInsecureNotTo()
    {
        var verifying = new InMemoryOriginTlsConnector().ScriptFailure("target.test", 443, OriginConnectionFailure.Refused);
        var insecure = new InMemoryOriginTlsConnector().ScriptFailure("target.test", 443, OriginConnectionFailure.Refused);

        await SendAsync(ProxyHead(ProxyPath, 3), [1, 2, 3], connector: verifying);
        await SendAsync(ProxyHead(ProxyPath, 3), [1, 2, 3], connector: insecure, trustAnyCertificate: true);

        Assert.IsTrue(verifying.Requests.Single().VerifyCertificate);
        Assert.IsFalse(insecure.Requests.Single().VerifyCertificate);
    }

    [TestMethod]
    public async Task AnswerAsync_TheTargetsPathAndQuery_AreForwardedAsTheRequestTarget()
    {
        var connection = new InMemoryConnection([Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n")]);
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("t.test", 8443, connection);

        await SendAsync(ProxyHead("/odoh-proxy?targethost=t.test%3A8443&targetpath=%2Fodoh%3Fa%3D1", 3), [1, 2, 3], connector: connector);

        var forwarded = Encoding.ASCII.GetString(connection.WrittenBytes);
        StringAssert.StartsWith(forwarded, "POST /odoh?a=1 HTTP/1.1\r\nHost: t.test:8443\r\n");
    }

    [TestMethod]
    public async Task AnswerAsync_PlainDnsQueryWhenAProxyIsOn_IsAnsweredAsBefore()
    {
        var query = Query("web.example.test", 1, id: 0);
        var head = $"POST /dns-query HTTP/1.1\r\nHost: a\r\nContent-Type: application/dns-message\r\nContent-Length: {query.Length}\r\nConnection: close\r\n\r\n";

        var run = await SendAsync(head, query, connector: new InMemoryOriginTlsConnector());

        StringAssert.Contains(Split(run.Written).Head, "\r\nContent-Type: application/dns-message\r\n");
        Assert.IsEmpty(run.Events.Events);
    }

    private static ObliviousDohTarget Target() => new(TargetPrivateKey, new SeededObliviousDohRandom(7));

    private static byte[] ForwardedRequest(byte[] sealedQuery) =>
    [
        .. Encoding.ASCII.GetBytes($"POST /dns-query HTTP/1.1\r\nHost: target.test\r\nContent-Type: application/oblivious-dns-message\r\nAccept: application/oblivious-dns-message\r\nContent-Length: {sealedQuery.Length}\r\nConnection: close\r\n\r\n"),
        .. sealedQuery,
    ];

    private static string ProxyHead(string target, int contentLength, string extraFields = "") =>
        $"POST {target} HTTP/1.1\r\nHost: a\r\nContent-Type: application/oblivious-dns-message\r\n{extraFields}Content-Length: {contentLength}\r\nConnection: close\r\n\r\n";

    private static InMemoryOriginTlsConnector Connector(byte[] targetAnswer) =>
        new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, new InMemoryConnection([targetAnswer]));

    private static ObliviousDohProxy Proxy(IOriginTlsConnector connector, bool trustAnyCertificate = false) =>
        new(connector, new ManualTimeProvider(), trustAnyCertificate);

    private static (string Head, byte[] Body) Split(byte[] written)
    {
        var end = written.AsSpan().IndexOf("\r\n\r\n"u8) + 4;
        return (Encoding.ASCII.GetString(written[..end]), written[end..]);
    }

    private static byte[] OpenAnswer(byte[] body, HpkeContext context, byte[] queryPlaintext)
    {
        var plaintext = OpenResponse(body, context, queryPlaintext);
        Assert.IsNotNull(plaintext);
        var length = (plaintext[0] << 8) | plaintext[1];
        return plaintext[2..(2 + length)];
    }

    // The handler as the target, serving the forwarded bytes: the answer the proxy's connection replays.
    private async Task<byte[]> TargetAnswersAsync(byte[] forwardedRequest)
    {
        var connection = new InMemoryConnection([forwardedRequest]);
        var context = Context(new RecordingSurlEventPublisher());
        var handler = new DnsOverHttpsHandler(DnsTestZones.LoadExample(), context, obliviousTarget: Target());

        await new Http1ConnectionServer(handler, context).ServeAsync(connection);

        return connection.WrittenBytes;
    }

    private async Task<(byte[] Written, RecordingSurlEventPublisher Events)> SendAsync(string head, byte[]? body, IOriginTlsConnector? connector, bool trustAnyCertificate = false)
    {
        var events = new RecordingSurlEventPublisher();
        var connection = new InMemoryConnection([(byte[])[.. Encoding.ASCII.GetBytes(head), .. body ?? []]]);
        var context = Context(events);
        var handler = new DnsOverHttpsHandler(DnsTestZones.LoadExample(), context, obliviousProxy: connector is null ? null : Proxy(connector, trustAnyCertificate));

        await new Http1ConnectionServer(handler, context).ServeAsync(connection);

        return (connection.WrittenBytes, events);
    }

    private async Task<byte[]> ServeHttp2Async(RecordingSurlEventPublisher events, IOriginTlsConnector connector, params byte[][] frames)
    {
        var context = Context(events);
        var handler = new DnsOverHttpsHandler(DnsTestZones.LoadExample(), context, obliviousProxy: Proxy(connector));
        var connection = new InMemoryConnection([(byte[])[.. Start, .. frames.SelectMany(frame => frame)]]);

        await new Http2ConnectionServer(handler, context, connection).ServeAsync();

        return connection.WrittenBytes;
    }

    private ExchangeContext Context(RecordingSurlEventPublisher events) => new ExchangeContext(
        1,
        new ListenUrl("dns", "127.0.0.1", 443).WithBoundPort(443),
        new IPEndPoint(IPAddress.Loopback, 443),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ManualTimeProvider(),
        TestContext.CancellationToken) with
    { Events = events, Faults = new ScriptedFaultPlan() };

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
