using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>Scripted answers (ADR-0201): after faults, before the content store, the request kept for read-back.</summary>
public sealed partial class HttpRequestAnswererTests
{
    [TestMethod]
    public async Task AnswerAsync_PostWithAScriptedRoute_AnswersItsStatusBodyAndFieldsAndKeepsTheRequest()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("post", "/orders", 201, "{\"id\":1}", "application/json", "Location: /orders/1", null, false);
        var body = new CopyingRequestBody(Encoding.UTF8.GetBytes("{\"sku\":\"a\"}"));
        var request = new HttpRequest("POST", "/orders?x=1", "example.test", [new("Authorization", "Bearer secret"), new("X-A", "b")], body);

        var answer = await ScriptedAnswerer(responses).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual("201 Created", $"{answer.Status.Code} {answer.Status.ReasonPhrase}");
        Assert.IsFalse(answer.IsRefusal);
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[]
            {
                new("Date", Date), new("Server", HttpResponseHead.ServerName), new("Location", "/orders/1"),
                new("Content-Type", "application/json"), new("Content-Length", "8"),
            },
            answer.Fields.ToArray());
        Assert.AreEqual("{\"id\":1}", Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
        var kept = Assert.ContainsSingle(responses.Requests);
        Assert.AreEqual("r1", kept.RouteId);
        Assert.AreEqual("/orders?x=1", kept.Target);
        Assert.AreEqual("{\"sku\":\"a\"}", Encoding.UTF8.GetString(kept.Body));
        Assert.AreEqual("redacted", kept.Headers.Single(field => field.Key == "Authorization").Value);
        Assert.AreEqual("b", kept.Headers.Single(field => field.Key == "X-A").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_ConnectEnvelopeRoute_AnswersTheExactBytesWithMatchingContentLength()
    {
        byte[] message = [0x0A, 0x02, 0x68, 0x69];
        byte[] envelope = [0x00, 0x00, 0x00, 0x00, (byte)message.Length, .. message, 0x02, 0x00, 0x00, 0x00, 0x02, 0x7B, 0x7D];
        var responses = new ScriptedHttpResponses();
        responses.AddBytesBody("POST", "/connect.v1.Svc/Call", 200, envelope, "application/connect+proto", null, null, false);

        var answer = await ScriptedAnswerer(responses).AnswerAsync(Request("POST", "/connect.v1.Svc/Call"), TestContext.CancellationToken);

        Assert.AreEqual(200, answer.Status.Code);
        CollectionAssert.AreEqual(envelope, ((HttpAnswerBody.Bytes)answer.Body).Content.ToArray());
        Assert.AreEqual("application/connect+proto", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        Assert.AreEqual(envelope.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), answer.Fields.Single(field => field.Key == "Content-Length").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_NoRouteMatches_AnswersAsEver()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("POST", "/orders", 201, null, null, null, null, false);
        var answerer = ScriptedAnswerer(responses);

        var post = await answerer.AnswerAsync(Request("POST", "/other"), TestContext.CancellationToken);
        var get = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(405, post.Status.Code);
        Assert.AreEqual(200, get.Status.Code);
        Assert.IsEmpty(responses.Requests);
    }

    [TestMethod]
    public async Task AnswerAsync_GetRouteOnAFileTheContentStoreHolds_AnswersTheScriptAndHeadSendsNoBody()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("GET", "/file.*", 200, "scripted", null, null, null, false);
        var answerer = ScriptedAnswerer(responses);

        var get = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);
        var head = await answerer.AnswerAsync(Request("HEAD", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual("scripted", Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)get.Body).Content.Span));
        Assert.AreEqual("text/plain; charset=utf-8", get.Fields.Single(field => field.Key == "Content-Type").Value);
        Assert.AreSame(HttpAnswerBody.None, head.Body);
        Assert.AreEqual("8", head.Fields.Single(field => field.Key == "Content-Length").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_NoContentRoute_SendsNoLengthAndNoBody()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("DELETE", "/orders/*", 204, null, null, null, null, false);

        var answer = await ScriptedAnswerer(responses).AnswerAsync(Request("DELETE", "/orders/7"), TestContext.CancellationToken);

        Assert.AreEqual("No Content", answer.Status.ReasonPhrase);
        Assert.IsFalse(answer.Fields.Any(field => field.Key == "Content-Length"));
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
    }

    [TestMethod]
    public async Task AnswerAsync_UnknownStatus_UsesAGenericReasonPhrase()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("*", "*", 299, null, "text/x", null, null, false);

        var answer = await ScriptedAnswerer(responses).AnswerAsync(Request("PATCH", "/anything"), TestContext.CancellationToken);

        Assert.AreEqual("299 Scripted", $"{answer.Status.Code} {answer.Status.ReasonPhrase}");
        Assert.AreEqual("text/x", answer.Fields.Single(field => field.Key == "Content-Type").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_ScriptedRouteAndAFaultRule_TheFaultWins()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("POST", "/orders", 201, null, null, null, null, false);
        var answerer = ScriptedAnswerer(responses, new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "503" }));

        var answer = await answerer.AnswerAsync(Request("POST", "/orders"), TestContext.CancellationToken);

        Assert.AreEqual(503, answer.Status.Code);
        Assert.IsEmpty(responses.Requests);
        Assert.AreEqual(1, responses.Routes.Single().Remaining ?? 1);
    }

    [TestMethod]
    public async Task AnswerAsync_RouteWithInterimResponses_CarriesThemInOrder_AndOneWithoutCarriesNone()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add(
            "GET", "/early", 200, "ok", null, null, null, false,
            [
                new HttpInterimResponse(new HttpStatus(103, "Early Hints"), [new("Link", "</s.css>; rel=preload")]),
                new HttpInterimResponse(new HttpStatus(104, "Upload Resumption Supported"), []),
            ]);
        responses.Add("GET", "/plain", 200, "ok", null, null, null, false);
        var answerer = ScriptedAnswerer(responses);

        var early = await answerer.AnswerAsync(Request("GET", "/early"), TestContext.CancellationToken);
        var plain = await answerer.AnswerAsync(Request("GET", "/plain"), TestContext.CancellationToken);

        Assert.AreEqual(200, early.Status.Code);
        Assert.AreEqual(new[] { 103, 104 }.Length, early.InterimResponses!.Count);
        Assert.AreEqual(103, early.InterimResponses[0].Status.Code);
        Assert.AreEqual("Link", early.InterimResponses[0].Fields.Single().Key);
        Assert.AreEqual(104, early.InterimResponses[1].Status.Code);
        Assert.IsTrue(plain.InterimResponses is null or { Count: 0 });
    }

    [TestMethod]
    public async Task AnswerAsync_RouteWithInterimResponsesAndAFaultRule_TheFaultAnswersWithNoInterimResponse()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("GET", "/early", 200, null, null, null, null, false, [new HttpInterimResponse(new HttpStatus(103, "Early Hints"), [new("Link", "</s.css>")])]);
        var answerer = ScriptedAnswerer(responses, new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "503" }));

        var answer = await answerer.AnswerAsync(Request("GET", "/early"), TestContext.CancellationToken);

        Assert.AreEqual(503, answer.Status.Code);
        Assert.IsTrue(answer.InterimResponses is null or { Count: 0 });
    }

    [TestMethod]
    public async Task AnswerAsync_RequestBodyPastTheBound_IsCutAndMarkedTruncated()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("PUT", "/big", 200, null, null, null, null, false);
        var body = new CopyingRequestBody(new byte[ScriptedHttpResponses.MaxRequestBodyBytes + 5]);

        await ScriptedAnswerer(responses).AnswerAsync(new HttpRequest("PUT", "/big", "example.test", [], body), TestContext.CancellationToken);

        var kept = Assert.ContainsSingle(responses.Requests);
        Assert.HasCount(ScriptedHttpResponses.MaxRequestBodyBytes, kept.Body);
        Assert.IsTrue(kept.IsBodyTruncated);
    }

    [TestMethod]
    public async Task AnswerAsync_BodyTheServerCannotRead_Answers400()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("POST", "/x", 200, null, null, null, null, false);
        var body = new CopyingRequestBody([], isReadable: false);

        var answer = await ScriptedAnswerer(responses).AnswerAsync(new HttpRequest("POST", "/x", "example.test", [], body), TestContext.CancellationToken);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_BodyThatEndsEarly_IsRefused()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("POST", "/x", 200, null, null, null, null, false);
        var body = new CopyingRequestBody([], outcome: HttpRequestBodyDiscardOutcome.TooLarge);

        var answer = await ScriptedAnswerer(responses).AnswerAsync(new HttpRequest("POST", "/x", "example.test", [], body), TestContext.CancellationToken);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.IsEmpty(responses.Requests);
    }

    private HttpRequestAnswerer ScriptedAnswerer(ScriptedHttpResponses responses, ScriptedFaultPlan? plan = null)
    {
        var contentStore = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken);
        if (plan is not null)
        {
            context = context with { Faults = plan, Events = new RecordingSurlEventPublisher() };
        }

        return new HttpRequestAnswerer(
            context, contentStore, new AnonymousAuthenticationPolicy().StartHttpConnection(null), scriptedResponses: responses);
    }

    // A request body that holds bytes and copies them out.
    private sealed class CopyingRequestBody(byte[] content, bool isReadable = true, HttpRequestBodyDiscardOutcome outcome = HttpRequestBodyDiscardOutcome.Discarded) : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => content.Length;

        public bool IsReadable => isReadable;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            Task.FromResult(HttpRequestBodyDiscardOutcome.Discarded);

        public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
        {
            await destination.WriteAsync(content, cancellationToken);

            return outcome;
        }
    }
}
