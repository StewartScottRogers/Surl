using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2720: SurlServerOptions.EventStreams serves a server-sent events stream (ADR-0220 decision 11); a test adds events
// live with RunStoreOperationAsync. Nothing waits on time: the reads wait on what the server wrote.
public sealed partial class SurlServerTests
{
    private const string EventStreamRequest = "GET /events HTTP/1.1\r\nHost: x\r\nAccept: text/event-stream\r\n\r\n";

    private static SurlServerOptions EventStreamOptions(params SurlSseStream[] streams)
    {
        var options = AnonymousHookOptions();
        options.EventStreams = streams;
        return options;
    }

    private Task<SurlStoreResult> SseOperationAsync(SurlServer server, string operation, params (string Name, string Value)[] given) =>
        server.RunStoreOperationAsync(
            new StoreName("sse"),
            operation,
            StoreArguments([.. given.Select(pair => (pair.Name, StoreArgumentValue.Text(pair.Value)))]),
            TestContext.CancellationToken);

    [TestMethod]
    public async Task StartAsync_AnOpenEventStream_ShowsItsFirstEventThenEachEventAddedLiveThenEndsWhenEnded()
    {
        var seams = new ApiTestSeams();
        var options = EventStreamOptions(new SurlSseStream("/events", "id: 1\ndata: first\n\n", Open: true));
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var client = new LiveFakeConnection();
        seams.ListenerFactory.Accept("http", client);

        client.Send(EventStreamRequest);
        var first = await client.WaitForOutputAsync("data: first\n\n", 0, ExchangeTimeLimit, TestContext.CancellationToken);
        var seen = client.WrittenToClient.Length;
        await SseOperationAsync(server, "add_event", ("path", "/events"), ("data", "live"), ("id", "2"));
        var second = await client.WaitForOutputAsync("data: live\n\n", seen, ExchangeTimeLimit, TestContext.CancellationToken);
        await SseOperationAsync(server, "end_stream", ("path", "/events"));
        await client.WaitForOutputAsync("0\r\n\r\n", seen, ExchangeTimeLimit, TestContext.CancellationToken);
        client.Close();

        StringAssert.StartsWith(first, "HTTP/1.1 200 ");
        StringAssert.Contains(first, "text/event-stream");
        StringAssert.Contains(second, "id: 2\ndata: live\n\n");
    }

    [TestMethod]
    public async Task StartAsync_AStreamWithTextOverTheSeedLimit_IsServedWhole()
    {
        var seams = new ApiTestSeams();
        var text = string.Concat(Enumerable.Range(0, 600).Select(number => $"data: event number {number}\n\n"));
        var options = EventStreamOptions(new SurlSseStream("/events", text, RetryMilliseconds: 1500, PaceMilliseconds: 0, KeepAliveMilliseconds: 0));
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", EventStreamRequest + "");

        Assert.IsGreaterThan(4096, text.Length);
        StringAssert.Contains(reply, "event number 599\n\n");
        StringAssert.Contains(reply, "retry: 1500\n");
    }

    [TestMethod]
    public async Task ResetAsync_AnEventStreamFromTheOptions_IsStillServed()
    {
        var seams = new ApiTestSeams();
        var options = EventStreamOptions(new SurlSseStream("/events", "data: kept\n\n"));
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        await server.ResetAsync(TestContext.CancellationToken);
        var reply = await ServeAsync(seams, "http", EventStreamRequest);

        StringAssert.Contains(reply, "data: kept\n\n");
    }

    [TestMethod]
    public async Task StartAsync_AnEventStreamTheStoreRefuses_ThrowsSurlServerStartExceptionNamingTheStream()
    {
        var options = EventStreamOptions(new SurlSseStream("events"));

        var refused = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, refused.ExitCode);
        StringAssert.StartsWith(refused.Lines[0], "EventStreams[0]: ");
    }

    [TestMethod]
    public async Task StartAsync_AnEventStreamWithNoHttpListenUrl_ThrowsSurlServerStartException()
    {
        var options = ApiTestSeams.Options("ftp://127.0.0.1:0/");
        options.EventStreams = [new SurlSseStream("/events")];

        var refused = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        StringAssert.StartsWith(refused.Lines[0], "EventStreams[0]: ");
    }
}
