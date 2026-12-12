using System.Text;
using Surl.Content;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>A stream path answered over each HTTP version through the real servers (ADR-0220 decision 3).</summary>
[TestClass]
public sealed class ServerSentEventServingTests
{
    private const string Events = "retry: 1000\n\nid: 1\ndata: one\n\nid: 2\ndata: two\n\n";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static ServerSentEventStreams Streams()
    {
        var streams = new ServerSentEventStreams();
        streams.Add("/events", ServerSentEventFile.Parse(Events), false);

        return streams;
    }

    private async Task<string> ServeHttp1Async(string request)
    {
        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var server = new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { EventStreams = Streams() };
        var connection = new InMemoryConnection([Ascii(request)]);

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token));

        return Latin1(connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_Http11GetOfAStreamPath_SendsChunkedOnePieceAnItemWithTheStreamHead()
    {
        var written = await ServeHttp1Async("GET /events HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");

        StringAssert.StartsWith(written, "HTTP/1.1 200 OK\r\n");
        Assert.Contains("Content-Type: text/event-stream\r\n", written, StringComparison.Ordinal);
        Assert.Contains("Cache-Control: no-store\r\n", written, StringComparison.Ordinal);
        Assert.Contains("Transfer-Encoding: chunked\r\n", written, StringComparison.Ordinal);
        Assert.IsFalse(written.Contains("Content-Length", StringComparison.Ordinal));
        StringAssert.EndsWith(written, "\r\n\r\nd\r\nretry: 1000\n\n\r\n11\r\nid: 1\ndata: one\n\n\r\n11\r\nid: 2\ndata: two\n\n\r\n0\r\n\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_Http10GetOfAStreamPath_SendsTheStreamAsIsAndTheCloseEndsIt()
    {
        var written = await ServeHttp1Async("GET /events HTTP/1.0\r\n\r\n");

        StringAssert.StartsWith(written, "HTTP/1.1 200 OK\r\n");
        Assert.IsFalse(written.Contains("Transfer-Encoding", StringComparison.Ordinal));
        StringAssert.EndsWith(written, "\r\n\r\n" + Events);
    }

    [TestMethod]
    public async Task ServeAsync_Http11GetWithLastEventIdOfTheLastEvent_Is204()
    {
        var written = await ServeHttp1Async("GET /events HTTP/1.1\r\nHost: x\r\nLast-Event-ID: 2\r\nConnection: close\r\n\r\n");

        StringAssert.StartsWith(written, "HTTP/1.1 204 No Content\r\n");
        Assert.IsFalse(written.Contains("Content-Type", StringComparison.Ordinal));
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeStreamAsync_Http2GetOfAStreamPath_SendsOneDataFramePerPieceThenEndStream()
    {
        var test = new Http2TestStream(new Http2RequestHead("GET", "/events", "127.0.0.1:18050", [], null, false), isBodyAnnounced: false, Token);
        var store = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token);
        var answerer = new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null), eventStreams: Streams());

        await new Http2StreamAnswerWriter(answerer, context).ServeStreamAsync(test.Stream, Token);

        var response = Http2TestClient.Responses(test.Connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("text/event-stream", response.Fields.Single(field => field.Name == "content-type").Value);
        Assert.AreEqual("no-store", response.Fields.Single(field => field.Name == "cache-control").Value);
        Assert.IsFalse(response.Fields.Any(field => field.Name == "content-length"));
        CollectionAssert.AreEqual(new[] { 13, 17, 17, 0 }, response.DataFrameLengths);
        Assert.AreEqual(Events, response.BodyText);
        Assert.IsTrue(response.EndedOnData);
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task Http3ProtocolServer_GetOfAStreamPath_SendsTheStreamAndEndsIt()
    {
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), EventStreams = Streams() };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/events", ("last-event-id", "1")), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("text/event-stream", response.Fields.Single(field => field.Name == "content-type").Value);
        Assert.AreEqual("retry: 1000\n\nid: 2\ndata: two\n\n", response.BodyText);
        Assert.IsTrue(response.Fin);
    }
}
