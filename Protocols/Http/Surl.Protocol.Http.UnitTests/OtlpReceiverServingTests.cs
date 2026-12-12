using System.Text;
using Surl.Content;
using Surl.Http2;
using Surl.Http3;
using Surl.Otlp;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>One OTLP receiver answering over each HTTP version through the real servers (ADR-0212 decision 2).</summary>
[TestClass]
public sealed class OtlpReceiverServingTests
{
    private const string TraceJson = "{\"resourceSpans\":[{\"scopeSpans\":[{\"spans\":[{\"traceId\":\"0102030405060708090a0b0c0d0e0f10\",\"spanId\":\"a1a2a3a4a5a6a7a8\",\"name\":\"GET /\"}]}]}]}";

    private static readonly byte[] TraceProtobuf =
        [0x0A, 0x27, 0x12, 0x25, 0x12, 0x23, 0x0A, 0x10, .. Enumerable.Repeat((byte)1, 16), 0x12, 0x08, .. Enumerable.Repeat((byte)2, 8), 0x2A, 0x05, .. "GET /"u8.ToArray()];

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static IContentFileSystem Files => StandardFileSystem();

    [TestMethod]
    public async Task ServeAsync_Http11ProtobufExport_Is200WithAnEmptyBodyAndTheSinkGetsTheSpan()
    {
        var sink = new HttpRequestAnswererTests.RecordingOtlpSink();
        var store = new ContentStore(Root, Files, ContentExposureOptions.ServeEverythingInsideTheRoot);
        var server = new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { OtlpReceiver = new OtlpReceiver(sink) };
        var head = Encoding.ASCII.GetBytes($"POST /v1/traces HTTP/1.1\r\nHost: x\r\nContent-Type: application/x-protobuf\r\nContent-Length: {TraceProtobuf.Length}\r\nConnection: close\r\n\r\n");
        var connection = new InMemoryConnection([head.Concat(TraceProtobuf).ToArray()]);

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token));

        var written = Latin1(connection.WrittenBytes);
        StringAssert.StartsWith(written, "HTTP/1.1 200 OK\r\n");
        Assert.Contains("Content-Type: application/x-protobuf\r\n", written, StringComparison.Ordinal);
        Assert.Contains("Content-Length: 0\r\n", written, StringComparison.Ordinal);
        StringAssert.EndsWith(written, "\r\n\r\n");
        Assert.AreEqual("GET /", Assert.ContainsSingle(sink.Spans).Name);
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeStreamAsync_Http2JsonExport_Is200WithAnEmptyObjectAndTheSinkGetsTheSpan()
    {
        var sink = new HttpRequestAnswererTests.RecordingOtlpSink();
        var head = new Http2RequestHead("POST", "/v1/traces", "127.0.0.1:18050", [new("content-type", "application/json")], TraceJson.Length, false);
        var test = new Http2TestStream(head, isBodyAnnounced: true, Token);
        test.Receive(TraceJson);
        test.End();
        var store = new ContentStore(Root, Files, ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token);
        var answerer = new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null), otlpReceiver: new OtlpReceiver(sink));

        await new Http2StreamAnswerWriter(answerer, context).ServeStreamAsync(test.Stream, Token);

        var response = Http2TestClient.Responses(test.Connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("application/json", response.Fields.Single(field => field.Name == "content-type").Value);
        Assert.AreEqual("{}", response.BodyText);
        Assert.AreEqual("GET /", Assert.ContainsSingle(sink.Spans).Name);
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task Http3ProtocolServer_ProtobufExport_Is200WithAnEmptyBodyAndTheSinkGetsTheSpan()
    {
        var sink = new HttpRequestAnswererTests.RecordingOtlpSink();
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), OtlpReceiver = new OtlpReceiver(sink) };
        await client.StartAsync(Token);

        client.Send(0, [.. client.Request("POST", "/v1/traces", ("content-type", "application/x-protobuf")), .. Http3TestClient.Frame(Http3FrameType.Data, TraceProtobuf)], fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("application/x-protobuf", response.Fields.Single(field => field.Name == "content-type").Value);
        Assert.AreEqual(string.Empty, response.BodyText);
        Assert.AreEqual("GET /", Assert.ContainsSingle(sink.Spans).Name);
    }
}
