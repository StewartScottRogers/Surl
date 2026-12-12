using System.IO.Compression;
using System.Text;
using static Surl.Otlp.ProtoBytes;

namespace Surl.Otlp;

/// <summary>The receiver's decisions (ADR-0212 decision 3), judged by the OTLP/HTTP specification's response rules.</summary>
[TestClass]
public sealed class OtlpReceiverTests
{
    private const string Protobuf = "application/x-protobuf";
    private const string Json = "application/json";
    private const string TraceJson = "{\"resourceSpans\":[{\"scopeSpans\":[{\"spans\":[{\"traceId\":\"0102030405060708090a0b0c0d0e0f10\",\"spanId\":\"a1a2a3a4a5a6a7a8\",\"name\":\"GET /\"}]}]}]}";

    private static readonly byte[] TraceProtobuf = LenField(1, LenField(2, LenField(2, LenField(1, Repeat(1, 16)), LenField(2, Repeat(2, 8)), StringField(5, "GET /"))));

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static byte[] Gzip(byte[] content)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest))
        {
            gzip.Write(content);
        }

        return output.ToArray();
    }

    [TestMethod]
    public void Claims_TheThreeExactPaths_AreClaimedAndNothingElseIs()
    {
        var receiver = new OtlpReceiver(new RecordingSink());

        Assert.IsTrue(receiver.Claims("/v1/traces"));
        Assert.IsTrue(receiver.Claims("/v1/metrics"));
        Assert.IsTrue(receiver.Claims("/v1/logs"));
        Assert.IsFalse(receiver.Claims("/v1/profiles"));
        Assert.IsFalse(receiver.Claims("/v1/traces/"));
        Assert.IsFalse(receiver.Claims("/V1/traces"));
        Assert.IsFalse(receiver.Claims("/otel/v1/traces"));
    }

    [TestMethod]
    public void Claims_WithAPrefix_ClaimsOnlyThePathsUnderIt()
    {
        var receiver = new OtlpReceiver(new RecordingSink(), "/otel");

        Assert.IsTrue(receiver.Claims("/otel/v1/traces"));
        Assert.IsTrue(receiver.Claims("/otel/v1/logs"));
        Assert.IsFalse(receiver.Claims("/v1/traces"));
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new OtlpReceiver(null!));
        Assert.Throws<ArgumentNullException>(() => new OtlpReceiver(new RecordingSink(), null!));
    }

    [TestMethod]
    public void Receive_APathItDoesNotOwn_Throws()
    {
        Assert.Throws<ArgumentException>(() => new OtlpReceiver(new RecordingSink()).Receive("/x", Json, null, Bytes("{}"), false));
    }

    [TestMethod]
    public void Receive_ProtobufTraceExport_Is200WithAnEmptyBodyAndTheSinkGetsTheSpans()
    {
        var sink = new RecordingSink();

        var reply = new OtlpReceiver(sink).Receive("/v1/traces", Protobuf, null, TraceProtobuf, false);

        Assert.AreEqual(200, reply.StatusCode);
        Assert.AreEqual(Protobuf, reply.ContentType);
        Assert.IsEmpty(reply.Body);
        var span = Assert.ContainsSingle(sink.Spans);
        Assert.AreEqual("GET /", span.Name);
        Assert.AreEqual(new OtlpExport("/v1/traces", OtlpEncoding.Protobuf, TraceProtobuf.Length), sink.Exports.Single());
    }

    [TestMethod]
    public void Receive_JsonTraceExport_Is200WithAnEmptyObjectAndTheSinkGetsTheSpans()
    {
        var sink = new RecordingSink();

        var reply = new OtlpReceiver(sink, "/otel").Receive("/otel/v1/traces", "Application/JSON; charset=utf-8", null, Bytes(TraceJson), false);

        Assert.AreEqual(200, reply.StatusCode);
        Assert.AreEqual(Json, reply.ContentType);
        Assert.AreEqual("{}", Encoding.ASCII.GetString(reply.Body));
        Assert.AreEqual("0102030405060708090a0b0c0d0e0f10", Assert.ContainsSingle(sink.Spans).TraceId);
        Assert.AreEqual("/otel/v1/traces", sink.Exports.Single().Path);
    }

    [TestMethod]
    public void Receive_EmptyExportsOfEverySignalInBothEncodings_AreKeptAs200()
    {
        var sink = new RecordingSink();
        var receiver = new OtlpReceiver(sink);

        foreach (var path in new[] { "/v1/traces", "/v1/metrics", "/v1/logs" })
        {
            Assert.AreEqual(200, receiver.Receive(path, Json, null, Bytes("{}"), false).StatusCode);
            Assert.AreEqual(200, receiver.Receive(path, Protobuf, null, Array.Empty<byte>(), false).StatusCode);
        }

        Assert.HasCount(6, sink.Exports);
        Assert.AreEqual(2, sink.SpanExports);
        Assert.AreEqual(2, sink.MetricExports);
        Assert.AreEqual(2, sink.LogExports);
    }

    [TestMethod]
    public void Receive_ProtobufMetricAndLogExports_ReachTheSink()
    {
        var sink = new RecordingSink();
        var receiver = new OtlpReceiver(sink);
        var metric = LenField(1, LenField(2, LenField(2, StringField(1, "requests"))));
        var log = LenField(1, LenField(2, LenField(2, StringField(3, "INFO"))));

        Assert.AreEqual(200, receiver.Receive("/v1/metrics", Protobuf, null, metric, false).StatusCode);
        Assert.AreEqual(200, receiver.Receive("/v1/logs", Protobuf, null, log, false).StatusCode);

        Assert.AreEqual("requests", Assert.ContainsSingle(sink.Metrics).Name);
        Assert.AreEqual("INFO", Assert.ContainsSingle(sink.Logs).SeverityText);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("text/plain")]
    [DataRow("application/protobuf")]
    [DataRow("")]
    public void Receive_AnUnknownContentType_Is415WithNoEncodingToAnswerIn(string? contentType)
    {
        var sink = new RecordingSink();

        var reply = new OtlpReceiver(sink).Receive("/v1/traces", contentType, null, Bytes(TraceJson), false);

        Assert.AreEqual(415, reply.StatusCode);
        Assert.IsNull(reply.ContentType);
        Assert.IsEmpty(reply.Body);
        Assert.IsEmpty(sink.Exports);
    }

    [TestMethod]
    [DataRow("br")]
    [DataRow("deflate")]
    [DataRow("gzip, identity")]
    public void Receive_AContentEncodingThatIsNeitherIdentityNorGzip_Is415(string contentEncoding)
    {
        var reply = new OtlpReceiver(new RecordingSink()).Receive("/v1/traces", Json, contentEncoding, Bytes(TraceJson), false);

        Assert.AreEqual(415, reply.StatusCode);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("identity")]
    [DataRow(" IDENTITY ")]
    public void Receive_NoEncodingOrIdentity_IsReadAsItIs(string contentEncoding)
    {
        var sink = new RecordingSink();

        var reply = new OtlpReceiver(sink).Receive("/v1/traces", Json, contentEncoding, Bytes(TraceJson), false);

        Assert.AreEqual(200, reply.StatusCode);
        Assert.ContainsSingle(sink.Spans);
    }

    [TestMethod]
    public void Receive_AGzipBody_IsDecodedAndTheDecodedSizeIsReported()
    {
        var sink = new RecordingSink();
        var plain = Bytes(TraceJson);

        var reply = new OtlpReceiver(sink).Receive("/v1/traces", Json, "GZIP", Gzip(plain), false);

        Assert.AreEqual(200, reply.StatusCode);
        Assert.ContainsSingle(sink.Spans);
        Assert.AreEqual(plain.Length, sink.Exports.Single().ByteCount);
    }

    [TestMethod]
    public void Receive_ABodyThatIsNotGzip_Is400WithAStatusBodyInTheRequestsEncoding()
    {
        var sink = new RecordingSink();

        var reply = new OtlpReceiver(sink).Receive("/v1/traces", Json, "gzip", Bytes(TraceJson), false);

        Assert.AreEqual(400, reply.StatusCode);
        Assert.AreEqual(Json, reply.ContentType);
        Assert.AreEqual("{\"code\":3,\"message\":\"invalid gzip\"}", Encoding.ASCII.GetString(reply.Body));
        Assert.IsEmpty(sink.Exports);
    }

    [TestMethod]
    public void Receive_AGzipBodyThatDecompressesPastSixteenMebibytes_Is413()
    {
        var sink = new RecordingSink();
        var compressed = Gzip(new byte[OtlpReceiver.MaxBodyBytes + 1]);

        var reply = new OtlpReceiver(sink).Receive("/v1/logs", Protobuf, "gzip", compressed, false);

        Assert.AreEqual(413, reply.StatusCode);
        Assert.AreEqual(Protobuf, reply.ContentType);
        CollectionAssert.AreEqual(OtlpStatusWriter.Write(OtlpEncoding.Protobuf, OtlpMalformed.ExportTooLarge), reply.Body);
        Assert.IsEmpty(sink.Exports);
    }

    [TestMethod]
    public void Receive_AGzipBodyOfExactlySixteenMebibytes_IsStillDecoded()
    {
        var sink = new RecordingSink();
        var json = new byte[OtlpReceiver.MaxBodyBytes];
        Array.Fill(json, (byte)' ');
        json[0] = (byte)'{';
        json[^1] = (byte)'}';

        var reply = new OtlpReceiver(sink).Receive("/v1/metrics", Json, "gzip", Gzip(json), false);

        Assert.AreEqual(200, reply.StatusCode);
        Assert.AreEqual(OtlpReceiver.MaxBodyBytes, sink.Exports.Single().ByteCount);
    }

    [TestMethod]
    public void Receive_ATruncatedBody_Is413()
    {
        var reply = new OtlpReceiver(new RecordingSink()).Receive("/v1/traces", Json, null, Bytes("{"), true);

        Assert.AreEqual(413, reply.StatusCode);
        Assert.AreEqual("{\"code\":3,\"message\":\"export too large\"}", Encoding.ASCII.GetString(reply.Body));
    }

    [TestMethod]
    public void Receive_APlainBodyPastSixteenMebibytes_Is413()
    {
        var reply = new OtlpReceiver(new RecordingSink()).Receive("/v1/traces", Protobuf, null, new byte[OtlpReceiver.MaxBodyBytes + 1], false);

        Assert.AreEqual(413, reply.StatusCode);
    }

    [TestMethod]
    [DataRow("/v1/traces")]
    [DataRow("/v1/metrics")]
    [DataRow("/v1/logs")]
    public void Receive_AMalformedBody_Is400WithAStatusBodyAndNothingReachesTheSink(string path)
    {
        var sink = new RecordingSink();
        var receiver = new OtlpReceiver(sink);

        var protobuf = receiver.Receive(path, Protobuf, null, new byte[] { 0x0A, 0x05, 0x01 }, false);
        var json = receiver.Receive(path, Json, null, Bytes("[]"), false);

        Assert.AreEqual(400, protobuf.StatusCode);
        Assert.AreEqual(Protobuf, protobuf.ContentType);
        CollectionAssert.AreEqual(OtlpStatusWriter.Write(OtlpEncoding.Protobuf, OtlpMalformed.TruncatedField), protobuf.Body);
        Assert.AreEqual(400, json.StatusCode);
        Assert.AreEqual(Json, json.ContentType);
        Assert.IsEmpty(sink.Exports);
    }

    private sealed class RecordingSink : IOtlpExportSink
    {
        public List<OtlpExport> Exports { get; } = [];

        public List<OtlpSpan> Spans { get; } = [];

        public List<OtlpMetric> Metrics { get; } = [];

        public List<OtlpLogRecord> Logs { get; } = [];

        public int SpanExports { get; private set; }

        public int MetricExports { get; private set; }

        public int LogExports { get; private set; }

        public void AcceptSpans(OtlpExport export, IReadOnlyList<OtlpSpan> spans)
        {
            Exports.Add(export);
            SpanExports++;
            Spans.AddRange(spans);
        }

        public void AcceptMetrics(OtlpExport export, IReadOnlyList<OtlpMetric> metrics)
        {
            Exports.Add(export);
            MetricExports++;
            Metrics.AddRange(metrics);
        }

        public void AcceptLogs(OtlpExport export, IReadOnlyList<OtlpLogRecord> logs)
        {
            Exports.Add(export);
            LogExports++;
            Logs.AddRange(logs);
        }
    }
}
