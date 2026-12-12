using System.IO.Compression;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Otlp;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The OTLP/HTTP receiver (ADR-0212 decision 3): after the login, faults and routes, before the content store.</summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string OtlpJsonTrace = "{\"resourceSpans\":[{\"scopeSpans\":[{\"spans\":[{\"traceId\":\"0102030405060708090a0b0c0d0e0f10\",\"spanId\":\"a1a2a3a4a5a6a7a8\",\"name\":\"GET /\"}]}]}]}";

    // ExportTraceServiceRequest { resource_spans { scope_spans { spans { trace_id, span_id, name } } } }, written from the field numbers.
    private static readonly byte[] OtlpProtobufTrace = OtlpField(1, OtlpField(2, OtlpField(2, [.. OtlpField(1, Enumerable.Repeat((byte)1, 16).ToArray()), .. OtlpField(2, Enumerable.Repeat((byte)2, 8).ToArray()), .. OtlpField(5, "GET /"u8.ToArray())])));

    private static byte[] OtlpField(int number, byte[] content) => [(byte)((number << 3) | 2), (byte)content.Length, .. content];

    private static HttpRequest OtlpRequest(string method, string target, byte[] body, params (string Name, string Value)[] fields) =>
        new(method, target, "example.test", [.. fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))], new CopyingRequestBody(body));

    private HttpRequestAnswerer OtlpAnswerer(RecordingOtlpSink sink, string prefix = "", ScriptedHttpResponses? routes = null, ScriptedFaultPlan? plan = null, IAuthenticationPolicy? policy = null)
    {
        var contentStore = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken);
        if (plan is not null)
        {
            context = context with { Faults = plan, Events = new RecordingSurlEventPublisher() };
        }

        return new HttpRequestAnswerer(
            context, contentStore, (policy ?? new AnonymousAuthenticationPolicy()).StartHttpConnection(null), scriptedResponses: routes, otlpReceiver: new OtlpReceiver(sink, prefix));
    }

    [TestMethod]
    public async Task AnswerAsync_ProtobufTraceExport_Is200WithTheEmptyResponseAndTheSinkGetsTheSpans()
    {
        var sink = new RecordingOtlpSink();

        var answer = await OtlpAnswerer(sink).AnswerAsync(OtlpRequest("POST", "/v1/traces", OtlpProtobufTrace, ("Content-Type", "application/x-protobuf")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.IsFalse(answer.IsRefusal);
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[]
            {
                new("Date", Date), new("Server", HttpResponseHead.ServerName), new("Content-Type", "application/x-protobuf"), new("Content-Length", "0"),
            },
            answer.Fields.ToArray());
        Assert.AreEqual(HttpAnswerBody.None, answer.Body);
        Assert.AreEqual("GET /", Assert.ContainsSingle(sink.Spans).Name);
    }

    [TestMethod]
    public async Task AnswerAsync_JsonTraceExport_Is200WithAnEmptyObjectAndTheSinkGetsTheSpans()
    {
        var sink = new RecordingOtlpSink();

        var answer = await OtlpAnswerer(sink).AnswerAsync(OtlpRequest("POST", "/v1/traces?x=1", Encoding.UTF8.GetBytes(OtlpJsonTrace), ("Content-Type", "application/json; charset=utf-8")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.AreEqual("application/json", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        Assert.AreEqual("2", answer.Fields.Single(field => field.Key == "Content-Length").Value);
        Assert.AreEqual("{}", Encoding.ASCII.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
        Assert.AreEqual("0102030405060708090a0b0c0d0e0f10", Assert.ContainsSingle(sink.Spans).TraceId);
    }

    [TestMethod]
    public async Task AnswerAsync_GzipJsonExport_IsDecodedAndAnswered200()
    {
        var sink = new RecordingOtlpSink();
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(OtlpJsonTrace));
        }

        var answer = await OtlpAnswerer(sink).AnswerAsync(OtlpRequest("POST", "/v1/traces", compressed.ToArray(), ("Content-Type", "application/json"), ("Content-Encoding", "gzip")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.ContainsSingle(sink.Spans);
    }

    [TestMethod]
    public async Task AnswerAsync_UnknownContentType_Is415WithAdr0186sTextAndTheSinkGetsNothing()
    {
        var sink = new RecordingOtlpSink();

        var answer = await OtlpAnswerer(sink).AnswerAsync(OtlpRequest("POST", "/v1/traces", Encoding.UTF8.GetBytes(OtlpJsonTrace), ("Content-Type", "text/plain")), TestContext.CancellationToken);

        Assert.AreEqual(415, answer.Status.Code);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual("text/plain; charset=utf-8", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        Assert.AreEqual("415 Unsupported Media Type\n", Encoding.ASCII.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
        Assert.IsEmpty(sink.Spans);
    }

    [TestMethod]
    public async Task AnswerAsync_ContentEncodingThatIsNotIdentityOrGzip_Is415()
    {
        var answer = await OtlpAnswerer(new RecordingOtlpSink()).AnswerAsync(OtlpRequest("POST", "/v1/logs", [], ("Content-Type", "application/json"), ("Content-Encoding", "br")), TestContext.CancellationToken);

        Assert.AreEqual(415, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_TwoContentTypeFields_Is415()
    {
        var answer = await OtlpAnswerer(new RecordingOtlpSink()).AnswerAsync(
            OtlpRequest("POST", "/v1/logs", Encoding.UTF8.GetBytes("{}"), ("Content-Type", "application/json"), ("Content-Type", "application/json")), TestContext.CancellationToken);

        Assert.AreEqual(415, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_MalformedJsonExport_Is400WithAStatusBodyInJson()
    {
        var sink = new RecordingOtlpSink();

        var answer = await OtlpAnswerer(sink).AnswerAsync(OtlpRequest("POST", "/v1/metrics", "[]"u8.ToArray(), ("Content-Type", "application/json")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual("application/json", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        StringAssert.StartsWith(Encoding.ASCII.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span), "{\"code\":3,\"message\":\"");
        Assert.IsEmpty(sink.Exports);
    }

    [TestMethod]
    public async Task AnswerAsync_MalformedProtobufExport_Is400WithAStatusBodyInProtobuf()
    {
        var answer = await OtlpAnswerer(new RecordingOtlpSink()).AnswerAsync(OtlpRequest("POST", "/v1/logs", [0x0A, 0x05, 0x01], ("Content-Type", "application/x-protobuf")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.AreEqual("application/x-protobuf", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        CollectionAssert.AreEqual(OtlpStatusWriter.Write(OtlpEncoding.Protobuf, OtlpMalformed.TruncatedField), ((HttpAnswerBody.Bytes)answer.Body).Content.ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_BadGzipBody_Is400()
    {
        var answer = await OtlpAnswerer(new RecordingOtlpSink()).AnswerAsync(OtlpRequest("POST", "/v1/traces", [1, 2, 3], ("Content-Type", "application/json"), ("Content-Encoding", "gzip")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.AreEqual("{\"code\":3,\"message\":\"invalid gzip\"}", Encoding.ASCII.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
    }

    [TestMethod]
    public async Task AnswerAsync_BodyPastSixteenMebibytes_Is413WithAStatusBodyAndTheSinkGetsNothing()
    {
        var sink = new RecordingOtlpSink();
        var body = new byte[OtlpReceiver.MaxBodyBytes + 1];

        var answer = await OtlpAnswerer(sink).AnswerAsync(OtlpRequest("POST", "/v1/traces", body, ("Content-Type", "application/x-protobuf")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.ContentTooLarge, answer.Status);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual("application/x-protobuf", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        CollectionAssert.AreEqual(OtlpStatusWriter.Write(OtlpEncoding.Protobuf, OtlpMalformed.ExportTooLarge), ((HttpAnswerBody.Bytes)answer.Body).Content.ToArray());
        Assert.IsEmpty(sink.Exports);
    }

    [TestMethod]
    public async Task AnswerAsync_BodyThatRunsPastTheUploadLimitWhileRead_IsRefusedAsAnyBodyIs()
    {
        var request = new HttpRequest("POST", "/v1/traces", "example.test", [new("Content-Type", "application/json")], new CopyingRequestBody([], outcome: HttpRequestBodyDiscardOutcome.TooLarge));

        var answer = await OtlpAnswerer(new RecordingOtlpSink()).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_ExportWithNoBodyAnnounced_IsReadAsEmptyAndRefusedAsMalformedJson()
    {
        var request = new HttpRequest("POST", "/v1/traces", "example.test", [new("Content-Type", "application/json")], new UnitTestRequestBody(isReadable: true, isAnnounced: false));

        var answer = await OtlpAnswerer(new RecordingOtlpSink()).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ExportWhoseBodyFramingIsNotRead_Is400AndRefused()
    {
        var request = new HttpRequest("POST", "/v1/traces", "example.test", [new("Content-Type", "application/json")], new UnitTestRequestBody(isReadable: false));

        var answer = await OtlpAnswerer(new RecordingOtlpSink()).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_OtherMethodOnAReceiverPath_Is405WithAllowPost()
    {
        var answer = await OtlpAnswerer(new RecordingOtlpSink()).AnswerAsync(Request("GET", "/v1/logs"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.MethodNotAllowed, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual("POST", answer.Fields.Single(field => field.Key == "Allow").Value);
        Assert.AreEqual("405 Method Not Allowed\n", Encoding.ASCII.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
    }

    [TestMethod]
    public async Task AnswerAsync_AFaultRuleOnThePath_AnswersBeforeTheReceiverAndTheSinkGetsNothing()
    {
        var sink = new RecordingOtlpSink();
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = "/v1/traces", Reply = "503" });

        var answer = await OtlpAnswerer(sink, plan: plan).AnswerAsync(OtlpRequest("POST", "/v1/traces", OtlpProtobufTrace, ("Content-Type", "application/x-protobuf")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.ServiceUnavailable, answer.Status);
        Assert.IsEmpty(sink.Exports);
    }

    [TestMethod]
    public async Task AnswerAsync_ARouteForTheSamePath_AnswersInsteadOfTheReceiver()
    {
        var sink = new RecordingOtlpSink();
        var routes = new ScriptedHttpResponses();
        routes.Add("POST", "/v1/traces", 503, "", null, "Retry-After: 1", null, false);

        var answer = await OtlpAnswerer(sink, routes: routes).AnswerAsync(OtlpRequest("POST", "/v1/traces", OtlpProtobufTrace, ("Content-Type", "application/x-protobuf")), TestContext.CancellationToken);

        Assert.AreEqual(503, answer.Status.Code);
        Assert.AreEqual("1", answer.Fields.Single(field => field.Key == "Retry-After").Value);
        Assert.IsEmpty(sink.Exports);
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestTheLoginRefuses_NeverReachesTheReceiver()
    {
        var sink = new RecordingOtlpSink();
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BasicChallenge], null));

        var answer = await OtlpAnswerer(sink, policy: policy).AnswerAsync(OtlpRequest("POST", "/v1/traces", OtlpProtobufTrace, ("Content-Type", "application/x-protobuf")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        Assert.IsEmpty(sink.Exports);
    }

    [TestMethod]
    public async Task AnswerAsync_PathOutsideTheThreeOrWithoutThePrefix_IsAnsweredAsBefore()
    {
        var sink = new RecordingOtlpSink();
        var answerer = OtlpAnswerer(sink, "/otel");

        var profiles = await answerer.AnswerAsync(OtlpRequest("POST", "/otel/v1/profiles", [], ("Content-Type", "application/json")), TestContext.CancellationToken);
        var unprefixed = await answerer.AnswerAsync(OtlpRequest("POST", "/v1/traces", [], ("Content-Type", "application/json")), TestContext.CancellationToken);
        var prefixed = await answerer.AnswerAsync(OtlpRequest("POST", "/otel/v1/traces", Encoding.UTF8.GetBytes(OtlpJsonTrace), ("Content-Type", "application/json")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.MethodNotAllowed, profiles.Status);
        Assert.AreEqual("GET, HEAD", profiles.Fields.Single(field => field.Key == "Allow").Value);
        Assert.AreEqual(HttpStatus.MethodNotAllowed, unprefixed.Status);
        Assert.AreEqual(HttpStatus.Ok, prefixed.Status);
        Assert.ContainsSingle(sink.Spans);
    }

    [TestMethod]
    public async Task AnswerAsync_WithoutAReceiver_APostToTheReceiverPathIsAnsweredAsBefore()
    {
        var contentStore = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken);
        var answerer = new HttpRequestAnswerer(context, contentStore, new AnonymousAuthenticationPolicy().StartHttpConnection(null));

        var answer = await answerer.AnswerAsync(OtlpRequest("POST", "/v1/traces", OtlpProtobufTrace, ("Content-Type", "application/x-protobuf")), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.MethodNotAllowed, answer.Status);
        Assert.AreEqual("GET, HEAD", answer.Fields.Single(field => field.Key == "Allow").Value);
    }

    /// <summary>An export sink that keeps what it was given.</summary>
    internal sealed class RecordingOtlpSink : IOtlpExportSink
    {
        public List<OtlpExport> Exports { get; } = [];

        public List<OtlpSpan> Spans { get; } = [];

        public void AcceptSpans(OtlpExport export, IReadOnlyList<OtlpSpan> spans)
        {
            Exports.Add(export);
            Spans.AddRange(spans);
        }

        public void AcceptMetrics(OtlpExport export, IReadOnlyList<OtlpMetric> metrics) => Exports.Add(export);

        public void AcceptLogs(OtlpExport export, IReadOnlyList<OtlpLogRecord> logs) => Exports.Add(export);
    }
}
