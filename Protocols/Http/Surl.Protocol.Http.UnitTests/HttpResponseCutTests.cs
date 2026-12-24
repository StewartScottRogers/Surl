using System.Text;
using Surl.Content;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// A <c>drop</c> rule with <c>after-bytes</c> at the command stage cuts the response on its path after that many body
/// bytes and leaves every other path whole, over HTTP/1.1, HTTP/2 and HTTP/3 (BL-2988; ADR-0141 amendment 6).
/// </summary>
[TestClass]
public sealed class HttpResponseCutTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static readonly FaultRule CutOrders = new("f1", FaultKind.Drop) { Stage = FaultStage.Command, Path = "/orders", AfterBytes = 7 };

    private static readonly FaultAppliedEvent CutApplied = new("f1", FaultKind.Drop, FaultStage.Command, 1, "/orders");

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeAsync_OverHttp11_CutsTheNamedPathAndLeavesAnotherWhole()
    {
        var events = new RecordingSurlEventPublisher();
        var connection = new InMemoryConnection(
            [HttpServerHarness.Ascii("GET /other HTTP/1.1\r\nHost: h\r\n\r\nGET /orders HTTP/1.1\r\nHost: h\r\n\r\n")],
            peerHalfClosesWhenExhausted: true);

        await new HttpProtocolServer(Store(), new AnonymousAuthenticationPolicy()).ServeAsync(connection, Context(events));

        var bodies = HttpServerHarness.Latin1(connection.WrittenBytes).Split("\r\n\r\n");
        Assert.HasCount(3, bodies);
        Assert.StartsWith("0123456789HTTP/1.1 200", bodies[1]);
        Assert.Contains("Content-Length: 10", bodies[1]);
        Assert.AreEqual("abcdefg", bodies[2]);
        Assert.IsTrue(connection.Aborted);
        Assert.AreEqual(CutApplied, events.Events.OfType<FaultAppliedEvent>().Single());
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeStreamAsync_OverHttp2_CutsTheNamedPathAndLeavesAnotherWhole()
    {
        var events = new RecordingSurlEventPublisher();
        var whole = await ServeHttp2Async("/other", events);
        var cut = await ServeHttp2Async("/orders", events);

        Assert.AreEqual("0123456789", whole.BodyText);
        Assert.IsTrue(whole.EndedOnData);
        Assert.IsNull(whole.ResetCode);
        Assert.AreEqual("abcdefg", cut.BodyText);
        Assert.IsFalse(cut.EndedOnData);
        Assert.AreEqual(Http2ErrorCode.InternalError, cut.ResetCode);
        Assert.AreEqual(CutApplied, events.Events.OfType<FaultAppliedEvent>().Single());
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task ServeRequestStreamAsync_OverHttp3_CutsTheNamedPathAndLeavesAnotherWhole()
    {
        var events = new RecordingSurlEventPublisher();
        using var client = new Http3TestClient { Handler = Answerer(events) };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/other"), fin: true);
        client.Send(4, client.Request("GET", "/orders"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0) && client.ResetCode(4) is not null, Token);

        Assert.AreEqual("0123456789", client.Response(0).BodyText);
        Assert.IsTrue(client.Response(0).Fin);
        Assert.AreEqual("abcdefg", client.Response(4).BodyText);
        Assert.AreEqual(0x102UL, client.ResetCode(4));
        Assert.AreEqual(CutApplied, events.Events.OfType<FaultAppliedEvent>().Single());
    }

    [TestMethod]
    public async Task AnswerAsync_ARefusedRequestOnTheCutPath_IsSentWholeAndNothingIsPublished()
    {
        var events = new RecordingSurlEventPublisher();

        var answer = await Answerer(events).AnswerAsync(new HttpRequest("PATCH", "/orders", "h", [], new BufferedRequestBody(ReadOnlyMemory<byte>.Empty)), Token);

        Assert.IsTrue(answer.IsRefusal);
        Assert.IsNull(answer.BodyCut);
        Assert.IsEmpty(events.Events.OfType<FaultAppliedEvent>());
    }

    [TestMethod]
    [DataRow("abcdefghij", "abcdefg", 1)]
    [DataRow("abcdefg", "abcdefg", 0)]
    public async Task ResponseOfAsync_ASealedAnswerWithACut_CarriesTheBytesBeforeIt(string body, string carried, int cuts)
    {
        var published = 0;
        var answer = new HttpAnswer(HttpStatus.Ok, [], new HttpAnswerBody.Bytes(HttpServerHarness.Ascii(body)), IsRefusal: false, LeavesRequestBodyUnread: false)
        {
            BodyCut = new HttpAnswerBodyCut(7, () => published++),
        };

        var response = await ObliviousInnerExchange.ResponseOfAsync(answer, 1024, Token);

        Assert.AreEqual(carried, Encoding.ASCII.GetString(response!.Content.Span));
        Assert.AreEqual(cuts, published);
    }

    private async Task<Http2TestResponse> ServeHttp2Async(string path, RecordingSurlEventPublisher events)
    {
        var head = new Http2RequestHead("GET", path, "127.0.0.1:18050", [], null, false);
        var test = new Http2TestStream(head, isBodyAnnounced: false, Token);

        await new Http2StreamAnswerWriter(Answerer(events), Context(events)).ServeStreamAsync(test.Stream, Token);

        return Http2TestClient.Responses(test.Connection.WrittenBytes)[1];
    }

    private HttpRequestAnswerer Answerer(RecordingSurlEventPublisher events) =>
        new(Context(events), Store(), new AnonymousAuthenticationPolicy().StartHttpConnection(null));

    private ExchangeContext Context(RecordingSurlEventPublisher events) =>
        HttpServerHarness.Context(new RecordingExchangeLog(), new FixedTimeProvider(HttpServerHarness.Now), Token) with
        {
            Faults = new PathFaultPlan(CutOrders),
            Events = events,
        };

    private static ContentStore Store() => new(
        HttpServerHarness.Root,
        HttpServerHarness.StandardFileSystem()
            .AddFile(Path.Join(HttpServerHarness.Root, "other"), Encoding.ASCII.GetBytes("0123456789"), HttpServerHarness.FileTime)
            .AddFile(Path.Join(HttpServerHarness.Root, "orders"), Encoding.ASCII.GetBytes("abcdefghij"), HttpServerHarness.FileTime),
        ContentExposureOptions.ServeEverythingInsideTheRoot);

    // The engine's matching is Surl.Core's; all a server test needs of it is that the rule answers its own path only.
    private sealed class PathFaultPlan(FaultRule rule) : IFaultPlan
    {
        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken) =>
            ValueTask.FromResult(point.Path == rule.Path ? rule : null);
    }
}
