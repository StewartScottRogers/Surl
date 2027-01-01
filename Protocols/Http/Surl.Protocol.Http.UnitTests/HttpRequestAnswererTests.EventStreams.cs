using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>An event stream path (ADR-0220 decisions 3 to 6): its head, resume, 204, HEAD, 405, the reader limit and the cut.</summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string TwoEvents = "id: 1\ndata: one\n\nid: 2\ndata: two\n\n";

    private static HttpRequest StreamRequest(string method = "GET", string? lastEventId = null, params string[] more) =>
        new(method, "/events?x=1", "example.test", [.. lastEventId is null ? [] : new[] { new KeyValuePair<string, string>("Last-Event-ID", lastEventId) }, .. more.Select(value => new KeyValuePair<string, string>("Last-Event-ID", value))],
            new UnitTestRequestBody(isReadable: true, isAnnounced: false));

    private HttpRequestAnswerer StreamAnswerer(ServerSentEventStreams streams, ScriptedHttpResponses? routes = null, IFaultPlan? plan = null, RecordingSurlEventPublisher? published = null)
    {
        var contentStore = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken);
        if (plan is not null)
        {
            context = context with { Faults = plan, Events = new RecordingSurlEventPublisher() };
        }

        if (published is not null)
        {
            context = context with { Events = published };
        }

        return new HttpRequestAnswerer(context, contentStore, new AnonymousAuthenticationPolicy().StartHttpConnection(null), scriptedResponses: routes, eventStreams: streams);
    }

    private static ServerSentEventStreams StreamsWith(string text, bool open = false)
    {
        var streams = new ServerSentEventStreams();
        streams.Add("/events", ServerSentEventFile.Parse(text), open);

        return streams;
    }

    private async Task<string> BodyTextOfAsync(HttpAnswer answer)
    {
        var text = new StringBuilder();
        await ((HttpAnswerBody.Streamed)answer.Body).WriteAsync(
            (piece, _) =>
            {
                text.Append(Encoding.UTF8.GetString(piece.Span));

                return ValueTask.CompletedTask;
            },
            TestContext.CancellationToken);

        return text.ToString();
    }

    [TestMethod]
    public async Task AnswerAsync_GetOfAStreamPath_Is200TextEventStreamNoStoreAndAStreamedBody()
    {
        var streams = StreamsWith("retry: 50\n\n" + TwoEvents);

        var answer = await StreamAnswerer(streams).AnswerAsync(StreamRequest(), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[] { new("Date", Date), new("Server", HttpResponseHead.ServerName), new("Content-Type", "text/event-stream"), new("Cache-Control", "no-store") },
            answer.Fields.ToArray());
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual("retry: 50\n\n" + TwoEvents, await BodyTextOfAsync(answer));
        Assert.AreEqual(0, streams.ReaderCount);
    }

    [TestMethod]
    public async Task AnswerAsync_GetWithLastEventId_SendsOnlyTheEventsAfterIt()
    {
        var answer = await StreamAnswerer(StreamsWith(TwoEvents)).AnswerAsync(StreamRequest(lastEventId: "1"), TestContext.CancellationToken);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("id: 2\ndata: two\n\n", await BodyTextOfAsync(answer));
    }

    [TestMethod]
    [DataRow("9")]
    [DataRow("")]
    public async Task AnswerAsync_GetWithAnUnknownOrEmptyLastEventId_RestartsFromTheFirstEvent(string lastEventId)
    {
        var answer = await StreamAnswerer(StreamsWith(TwoEvents)).AnswerAsync(StreamRequest(lastEventId: lastEventId), TestContext.CancellationToken);

        Assert.AreEqual(TwoEvents, await BodyTextOfAsync(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_GetWithALastEventIdTheServerNeverGets_IsTreatedAsNone()
    {
        var answerer = StreamAnswerer(StreamsWith(TwoEvents));
        var twice = StreamRequest("GET", "1", "1");
        var tooLong = StreamRequest(lastEventId: new string('1', 1025));
        var withNul = StreamRequest(lastEventId: "1\0");

        foreach (var request in new[] { twice, tooLong, withNul })
        {
            var answer = await answerer.AnswerAsync(request, TestContext.CancellationToken);

            Assert.AreEqual(TwoEvents, await BodyTextOfAsync(answer));
        }
    }

    [TestMethod]
    [DataRow(1024, "id: 2\ndata: two\n\n", DisplayName = "1024 characters are honoured")]
    [DataRow(1025, null, DisplayName = "1025 characters are treated as none")]
    public async Task AnswerAsync_GetWithALongLastEventId_HonoursItUpTo1024Characters(int length, string? expected)
    {
        var id = new string('a', length);
        var text = $"id: {id}\ndata: one\n\nid: 2\ndata: two\n\n";

        var answer = await StreamAnswerer(StreamsWith(text)).AnswerAsync(StreamRequest(lastEventId: id), TestContext.CancellationToken);

        Assert.AreEqual(expected ?? text, await BodyTextOfAsync(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_FiniteStreamTheClientHasReadToItsLastEvent_Is204WithNoContentType()
    {
        var answer = await StreamAnswerer(StreamsWith(TwoEvents)).AnswerAsync(StreamRequest(lastEventId: "2"), TestContext.CancellationToken);

        Assert.AreEqual(204, answer.Status.Code);
        CollectionAssert.AreEqual(new KeyValuePair<string, string>[] { new("Date", Date), new("Server", HttpResponseHead.ServerName) }, answer.Fields.ToArray());
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
    }

    [TestMethod]
    public async Task AnswerAsync_FiniteStreamWithNoEvents_Is204()
    {
        var answer = await StreamAnswerer(StreamsWith(string.Empty)).AnswerAsync(StreamRequest(), TestContext.CancellationToken);

        Assert.AreEqual(204, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_FiniteStreamWithEventsAndNoLastEventId_Is200EveryTime()
    {
        var answerer = StreamAnswerer(StreamsWith(TwoEvents));

        var first = await answerer.AnswerAsync(StreamRequest(), TestContext.CancellationToken);
        var second = await answerer.AnswerAsync(StreamRequest(), TestContext.CancellationToken);

        Assert.AreEqual(TwoEvents, await BodyTextOfAsync(first));
        Assert.AreEqual(TwoEvents, await BodyTextOfAsync(second));
    }

    [TestMethod]
    public async Task AnswerAsync_EndedStream_Is204WhateverLastEventIdSays()
    {
        var streams = StreamsWith(TwoEvents, open: true);
        streams.Streams.Single().End();

        var answer = await StreamAnswerer(streams).AnswerAsync(StreamRequest(lastEventId: "1"), TestContext.CancellationToken);

        Assert.AreEqual(204, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_OpenStreamTheClientHasReadToItsLastEvent_Is200AndHoldsForTheNextEvent()
    {
        var streams = StreamsWith(TwoEvents, open: true);
        var answer = await StreamAnswerer(streams).AnswerAsync(StreamRequest(lastEventId: "2"), TestContext.CancellationToken);
        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual(1, streams.ReaderCount);

        streams.Streams.Single().Append(ServerSentEvent.CreateEvent("three", "3"));
        streams.Streams.Single().End();

        Assert.AreEqual("id: 3\ndata: three\n\n", await BodyTextOfAsync(answer));
        Assert.AreEqual(0, streams.ReaderCount);
    }

    [TestMethod]
    public async Task AnswerAsync_HeadOfAStreamPath_IsTheSameHeadWithNoBodyAndNoReader()
    {
        var streams = StreamsWith(TwoEvents);
        var answerer = StreamAnswerer(streams);

        var head = await answerer.AnswerAsync(StreamRequest("HEAD"), TestContext.CancellationToken);
        var get = await answerer.AnswerAsync(StreamRequest(), TestContext.CancellationToken);

        Assert.AreEqual(200, head.Status.Code);
        CollectionAssert.AreEqual(get.Fields.ToArray(), head.Fields.ToArray());
        Assert.AreSame(HttpAnswerBody.None, head.Body);
        Assert.AreEqual(1, streams.ReaderCount);
        Assert.AreEqual(TwoEvents, await BodyTextOfAsync(get));
    }

    [TestMethod]
    [DataRow("POST")]
    [DataRow("OPTIONS")]
    [DataRow("FOO")]
    public async Task AnswerAsync_AnyOtherMethodOnAStreamPath_Is405WithAllowGetHead(string method)
    {
        var answer = await StreamAnswerer(StreamsWith(TwoEvents)).AnswerAsync(StreamRequest(method), TestContext.CancellationToken);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.AreEqual("GET, HEAD", answer.Fields.Single(field => field.Key == "Allow").Value);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_ARouteForTheStreamPath_OverridesTheStream()
    {
        var routes = new ScriptedHttpResponses();
        routes.Add("GET", "/events", 200, "scripted", null, null, null, false);
        var streams = StreamsWith(TwoEvents);

        var answer = await StreamAnswerer(streams, routes).AnswerAsync(StreamRequest(), TestContext.CancellationToken);

        Assert.AreEqual("scripted", Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
        Assert.AreEqual(0, streams.ReaderCount);
    }

    [TestMethod]
    public async Task AnswerAsync_APathThatIsNoStream_IsServedAsBefore()
    {
        var answerer = StreamAnswerer(StreamsWith(TwoEvents));

        var file = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);
        var missing = await answerer.AnswerAsync(Request("GET", "/events2"), TestContext.CancellationToken);

        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(file.Body);
        Assert.AreEqual(404, missing.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestBodyThePathCannotTake_IsRefusedAsEveryGetIs()
    {
        var body = new OversizedRequestBody();
        var request = new HttpRequest("GET", "/events", "example.test", [], body);

        var answer = await StreamAnswerer(StreamsWith(TwoEvents)).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(413, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_GetOfAStreamPathWithABodyTheServerCannotRead_LeavesItUnreadAndStillAnswers()
    {
        var body = new UnitTestRequestBody(isReadable: false);
        var request = new HttpRequest("GET", "/events", "example.test", [], body);

        var answer = await StreamAnswerer(StreamsWith(TwoEvents)).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.IsTrue(answer.LeavesRequestBodyUnread);
        Assert.AreEqual(0, body.DiscardCount);
    }

    [TestMethod]
    public async Task AnswerAsync_AReaderPastTheLimit_Is503WithRetryAfterAndTheErrorText()
    {
        var streams = StreamsWith(TwoEvents);
        var held = Enumerable.Range(0, ServerSentEventStreams.MaxReaders).Select(_ => streams.TryEnterReader(CancellationToken.None)).ToList();

        var answer = await StreamAnswerer(streams).AnswerAsync(StreamRequest(), TestContext.CancellationToken);

        Assert.AreEqual(503, answer.Status.Code);
        Assert.AreEqual("1", answer.Fields.Single(field => field.Key == "Retry-After").Value);
        AssertErrorText(answer, "503 Service Unavailable");
        Assert.HasCount(ServerSentEventStreams.MaxReaders, held);
    }

    [TestMethod]
    public async Task AnswerAsync_ADropRuleWithAfterBytesOnTheStreamPath_CutsTheStreamAfterThatManyBytesAndPublishesTheRule()
    {
        var rule = new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command, Path = "/events", AfterBytes = 20 };
        var streams = StreamsWith(TwoEvents);

        var answer = await StreamAnswerer(streams, plan: new ScriptedFaultPlan(rule)).AnswerAsync(StreamRequest(), TestContext.CancellationToken);
        var text = new StringBuilder();
        var thrown = await Assert.ThrowsAsync<IOException>(() => ((HttpAnswerBody.Streamed)answer.Body).WriteAsync(
            (piece, _) =>
            {
                text.Append(Encoding.UTF8.GetString(piece.Span));

                return ValueTask.CompletedTask;
            },
            TestContext.CancellationToken));

        Assert.AreEqual(200, answer.Status.Code);
        Assert.IsFalse(answer.DropsExchange);
        Assert.AreEqual("id: 1\ndata: one\n\nid:", text.ToString());
        Assert.Contains("20 bytes", thrown.Message, StringComparison.Ordinal);
        Assert.AreEqual(0, streams.ReaderCount);
    }

    [TestMethod]
    public async Task AnswerAsync_ADropRuleWithAfterBytesOnAPathThatIsNoStream_CutsThatAnswer()
    {
        var rule = new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command, AfterBytes = 20 };

        var answer = await StreamAnswerer(StreamsWith(TwoEvents), plan: new ScriptedFaultPlan(rule)).AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.IsFalse(answer.DropsExchange);
        Assert.AreEqual(20, answer.BodyCut?.AfterBytes);
    }

    private sealed class OversizedRequestBody : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => null;

        public bool IsReadable => true;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            Task.FromResult(HttpRequestBodyDiscardOutcome.TooLarge);

        public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The answerer copied a request body.");
    }
}
